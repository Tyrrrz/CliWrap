using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CliWrap.Builders;
using CliWrap.Exceptions;
using CliWrap.Utils;
using CliWrap.Utils.Extensions;
using PowerKit.Extensions;

namespace CliWrap;

public partial class Command
{
    // Unlike ShellExecute, CreateProcess (which Process.Start uses) does not resolve scripts (.cmd/.bat) by their
    // extension-less file names. This is an issue because programs like NPM provide their CLI on Windows via script
    // files and not regular executable files (.exe). To support these scenarios, we perform our own path resolution
    // that takes PATHEXT into account.
    internal string GetOptimallyQualifiedTargetFilePath()
    {
        // Full path resolution is only required for Windows
        if (!OperatingSystem.IsWindows())
            return TargetFilePath;

        // System.Diagnostics.Process ignores the spaces and the quotes around the file path, so we do the same.
        // This is also required to correctly recognize scripts, which get special treatment later.
        var targetFilePath = TargetFilePath.Trim('"', ' ');

        // Fully qualified paths need no extra resolution
        if (Path.IsPathFullyQualified(targetFilePath))
            return targetFilePath;

        // We only append these extensions, even though PATHEXT may list others (.vbs, .js, etc.),
        // because those require ShellExecute to actually run.
        var candidateExtensions = new[] { ".exe", ".bat", ".cmd" };

        // File names that already end with one of the extensions that are considered executable are not transformed,
        // i.e., "tool.com" is never resolved to "tool.com.exe", even if we cannot actually run the former.
        var targetFileHasExecutableExtension = candidateExtensions
            .Concat(Environment.GetPathExtensions())
            .Any(e =>
                string.Equals(
                    e,
                    Path.GetExtension(targetFilePath),
                    StringComparison.OrdinalIgnoreCase
                )
            );

        var targetFilePathVariants = targetFileHasExecutableExtension
            ? [targetFilePath]
            : candidateExtensions
                // Don't use Path.ChangeExtension(...) because the filename may have a dot in its name,
                // even if it doesn't translate into a valid extension.
                .Select(e => targetFilePath + e)
                // Try the extension-less form too, but last (same behavior as Windows).
                // For example, NPM provides npm.cmd and npm (extension-less shell script) in one package,
                // so it's important we match on npm.cmd first if it exists.
                .Append(targetFilePath);

        var probeDirectoryPaths =
            targetFilePath.Contains(Path.DirectorySeparatorChar)
            || targetFilePath.Contains(Path.AltDirectorySeparatorChar)
                // If the file path contains directory segments (i.e., it is a relative path), we only resolve against
                // the current working directory only.
                ? [Directory.GetCurrentDirectory()]
                // Otherwise, we resolve against the standard probe directories
                : Environment.GetProbeDirectoryPaths();

        var resolvedFilePath = (
            from probeDirectoryPath in probeDirectoryPaths
            from targetFilePathVariant in targetFilePathVariants
            select Path.Combine(probeDirectoryPath, targetFilePathVariant)
        ).FirstOrDefault(File.Exists);

        return !string.IsNullOrWhiteSpace(resolvedFilePath)
            ? resolvedFilePath
            // If nothing is found, the name is passed on as is, so the process fails to start with a clear error
            : targetFilePath;
    }

    private async Task PipeStandardInputAsync(
        Process process,
        CancellationToken cancellationToken = default
    )
    {
        if (!process.StartInfo.RedirectStandardInput)
            return;

        await using (process.StandardInput.BaseStream.ToAsyncDisposable())
        {
            var copyTask = StandardInputPipe.CopyToAsync(
                process.StandardInput.BaseStream,
                cancellationToken
            );

            try
            {
                await copyTask
                    // The input pipe may never respond to cancellation, so we add a fallback
                    // that drops the task and returns early when cancellation is requested.
                    // This prevents hanging when the process exits before consuming all stdin data.
                    // https://github.com/Tyrrrz/CliWrap/issues/74
                    // Update: after some retrospection, I think it was a bad design decision to
                    // take responsibility for adding a timeout on a user-provided pipe source.
                    // It should be the user's responsibility to ensure that their pipe source
                    // respects cancellation. Otherwise, we may as well add such fallbacks everywhere.
                    .WaitAsync(cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // We tried to cancel the copy task, but it may have not cooperated and may still be
                // running in the background. To make sure its exception doesn't bubble up to the scheduler,
                // we explicitly observe it.
                _ = copyTask.Catch();

                throw;
            }
            catch (IOException ex)
                // Don't catch derived exceptions, such as FileNotFoundException, to avoid false positives.
                // We also can't rely on process.HasExited here because of potential race conditions.
                when (ex.GetType() == typeof(IOException))
            {
                // Expect IOException: "The pipe has been ended" (Windows) or "Broken pipe" (Unix).
                // This may happen if the process terminated before the pipe has been exhausted.
                // It's not an exceptional situation because the process may not need the entire
                // stdin to complete successfully.
            }
        }
    }

    private async Task PipeStandardOutputAsync(
        Process process,
        CancellationToken cancellationToken = default
    )
    {
        if (!process.StartInfo.RedirectStandardOutput)
            return;

        await using (process.StandardOutput.BaseStream.ToAsyncDisposable())
        {
            await StandardOutputPipe
                .CopyFromAsync(process.StandardOutput.BaseStream, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task PipeStandardErrorAsync(
        Process process,
        CancellationToken cancellationToken = default
    )
    {
        if (!process.StartInfo.RedirectStandardError)
            return;

        await using (process.StandardError.BaseStream.ToAsyncDisposable())
        {
            await StandardErrorPipe
                .CopyFromAsync(process.StandardError.BaseStream, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task<int> ExecuteAsync(
        Process process,
        CancellationToken forcefulCancellationToken = default,
        CancellationToken gracefulCancellationToken = default
    )
    {
        using var _ = process;

        // Used to trigger forceful cancellation also if an exception is thrown within this method,
        // for example by the consumer-provided pipes. This ensures that the underlying process
        // never outlives the execution of this method, which is one of CliWrap's guarantees.
        using var forcefulCancellationOrShutdownOrPanicCts =
            CancellationTokenSource.CreateLinkedTokenSource(
                forcefulCancellationToken,
                ShutdownSignal.Token
            );

        // Used to trigger cancellation of the stdin pipe also when the process exits. The process may
        // exit without fully consuming all of the stdin data, so we want to avoid waiting for the
        // pipe to finish if there's nothing reading from it anymore.
        using var forcefulCancellationOrShutdownOrPanicOrExitCts =
            CancellationTokenSource.CreateLinkedTokenSource(
                forcefulCancellationOrShutdownOrPanicCts.Token
            );

        // Kill the process when forceful termination (via cancellation or shutdown or panic) is requested
        await using var _1 = forcefulCancellationOrShutdownOrPanicCts
            .Token.Register(() => process.TryKill())
            .ToAsyncDisposable();

        // Send an interrupt signal to the process when graceful termination is requested
        await using var _2 = gracefulCancellationToken
            .Register(() => process.TryInterrupt())
            .ToAsyncDisposable();

        // Start piping streams in the background. In the event that any of the tasks fail,
        // the corresponding standard stream(s) will be closed, so there is no risk of a deadlock.
        // Output and error streams may legally outlive the process, so we don't cancel them on exit.
        var stdInTask = PipeStandardInputAsync(
            process,
            forcefulCancellationOrShutdownOrPanicOrExitCts.Token
        );
        var stdOutTask = PipeStandardOutputAsync(
            process,
            forcefulCancellationOrShutdownOrPanicCts.Token
        );
        var stdErrTask = PipeStandardErrorAsync(
            process,
            forcefulCancellationOrShutdownOrPanicCts.Token
        );

        // Wait for the process to exit normally or get killed
        var processTask = process.WaitForExitAsync(
            // We deliberately don't time out here because we don't want to leave a detached running process.
            // If the user wants to end the execution early, they can already do so by triggering cancellation
            // and killing the process. All this timeout would help us with is handle a rare edge case where
            // the kill signal is sent but the process doesn't terminate for some reason. However, we don't
            // really have anything we can do in that situation anyway.
            CancellationToken.None
        );

        try
        {
            // Check on the background tasks as they complete
            await foreach (
                var completedTask in Task.WhenEach(stdInTask, stdOutTask, stdErrTask, processTask)
                    .ConfigureAwait(false)
            )
            {
                // If the process task has finished, trigger the corresponding signal to cancel the
                // stdin pipe task since the process can't read any more data from it.
                if (completedTask == processTask)
                {
                    await forcefulCancellationOrShutdownOrPanicOrExitCts
                        .CancelAsync()
                        .ConfigureAwait(false);
                }
                // If a piping task failed while the process is still running, proactively terminate the process.
                // It may continue running for a while even with the corresponding standard stream(s) closed, so
                // we want to cut the wait short since we're going to throw an exception down the line anyway.
                else if (
                    (
                        completedTask == stdInTask
                        || completedTask == stdOutTask
                        || completedTask == stdErrTask
                    )
                    && !completedTask.IsCompletedSuccessfully
                    && !processTask.IsCompleted
                )
                {
                    await forcefulCancellationOrShutdownOrPanicCts
                        .CancelAsync()
                        .ConfigureAwait(false);
                }
            }

            // Join all tasks and propagate exceptions. If any of the tasks faulted, this will throw an aggregation
            // of their exceptions. If some tasks failed while others were cancelled, then the failures take
            // precedence and the cancellation exceptions will be suppressed. If none of the tasks failed but
            // some or all were cancelled, then a single cancellation exception will be thrown.
            await Task.WhenAll(stdInTask, stdOutTask, stdErrTask, processTask)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException ex)
            when (ex.CancellationToken == forcefulCancellationOrShutdownOrPanicCts.Token
                || ex.CancellationToken == forcefulCancellationOrShutdownOrPanicOrExitCts.Token
            )
        {
            // Cancellation was either requested by the consumer or triggered internally. Consumer-initiated
            // cancellations will be reported separately later, while the internal ones shouldn't be reported.
        }
        finally
        {
            // The process must never outlive the execution of this method
            await processTask.ConfigureAwait(false);
        }

        // Report forceful cancellation
        if (forcefulCancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(
                "Command execution canceled. "
                    + $"Underlying process ({process.FileName}#{process.Id}) was forcefully terminated.",
                forcefulCancellationToken
            );
        }

        // Report graceful cancellation
        if (gracefulCancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(
                "Command execution canceled. "
                    + $"Underlying process ({process.FileName}#{process.Id}) was gracefully terminated.",
                gracefulCancellationToken
            );
        }

        // Validate the exit code if required
        if (process.ExitCode != 0 && Validation.HasFlag(CommandResultValidation.ZeroExitCode))
        {
            throw new CommandExecutionException(
                this,
                process.ExitCode,
                $"""
                Command execution failed because the underlying process ({process.FileName}#{process.Id}) returned a non-zero exit code ({process.ExitCode}).

                Command:
                {this}

                You can suppress this validation by calling `{nameof(WithValidation)}({nameof(
                    CommandResultValidation
                )}.{nameof(CommandResultValidation.None)})` on the command.
                """
            );
        }

        return process.ExitCode;
    }

    private CommandTask<CommandResult> ExecuteAsync(
        ProcessStartInfo processStartInfo,
        Action<Process>? configureProcess = null,
        CancellationToken forcefulCancellationToken = default,
        CancellationToken gracefulCancellationToken = default
    )
    {
        var process = new Process { StartInfo = processStartInfo };

        try
        {
            // This method may fail, and we want to propagate the exceptions immediately instead
            // of wrapping them in a task, so it needs to be executed in a synchronous context.
            // https://github.com/Tyrrrz/CliWrap/issues/139
            try
            {
                if (!process.Start())
                {
                    throw new InvalidOperationException(
                        $"Failed to start a process with file path '{process.StartInfo.FileName}'. "
                            + "Target file is not an executable or lacks the 'execute' permission."
                    );
                }
            }
            catch (Win32Exception ex)
            {
                throw new Win32Exception(
                    $"Failed to start a process with file path '{process.StartInfo.FileName}'. "
                        + "Target file or working directory doesn't exist, the provided credentials are invalid, or the resource policy cannot be set due to insufficient permissions. "
                        + "See the inner exception for more information.",
                    ex
                );
            }

            var startTime = DateTimeOffset.Now;

            // Extract this before the process is disposed
            var processId = process.Id;

            // Apply resource policy (must happen after start)
            try
            {
#pragma warning disable CA1416
                if (ResourcePolicy.Priority is not null)
                    process.PriorityClass = ResourcePolicy.Priority.Value;

                if (ResourcePolicy.Affinity is not null)
                    process.ProcessorAffinity = ResourcePolicy.Affinity.Value;

                if (ResourcePolicy.MinWorkingSet is not null)
                    process.MinWorkingSet = ResourcePolicy.MinWorkingSet.Value;

                if (ResourcePolicy.MaxWorkingSet is not null)
                    process.MaxWorkingSet = ResourcePolicy.MaxWorkingSet.Value;
#pragma warning restore CA1416
            }
            catch (NotSupportedException ex)
            {
                throw new NotSupportedException(
                    "Cannot start a process with the provided resource policy. "
                        + "Setting custom priority, affinity, and/or working set limits is not supported on this platform.",
                    ex
                );
            }
            catch (InvalidOperationException)
            {
                // This exception could indicate that the process has exited before we had a chance to set the policy.
                // This is not an exceptional situation, so we don't need to do anything here.
            }

            // Apply user-provided configuration (must happen after resource policy)
            configureProcess?.Invoke(process);

            return ExecuteAsync(process, forcefulCancellationToken, gracefulCancellationToken)
                // Convert normal task to our task
                .Pipe(task => new CommandTask<int>(task, processId))
                // Transform the exit code into a proper result object
                .Wrap(async task => new CommandResult(
                    await task.ConfigureAwait(false),
                    startTime,
                    DateTimeOffset.Now
                ));
        }
        catch
        {
            process.Dispose();
            throw;
        }
    }

    /// <summary>
    /// <inheritdoc cref="ExecuteAsync(CancellationToken, CancellationToken)" />
    /// This overload allows you to directly configure the underlying process, and should
    /// only be used in rare cases when you need to break out of the abstraction model
    /// provided by CliWrap.
    /// This overload comes with no warranty and using it may lead to unexpected behavior.
    /// </summary>
    // Added to facilitate running the command without redirecting some/all of the streams
    // https://github.com/Tyrrrz/CliWrap/issues/79
    public CommandTask<CommandResult> ExecuteAsync(
        Action<ProcessStartInfo>? configureProcessStartInfo,
        Action<Process>? configureProcess = null,
        CancellationToken forcefulCancellationToken = default,
        CancellationToken gracefulCancellationToken = default
    )
    {
        var targetFilePath = GetOptimallyQualifiedTargetFilePath();

        var processStartInfo = new ProcessStartInfo
        {
            FileName = targetFilePath,
            WorkingDirectory = WorkingDirPath,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            // This option only works on Windows and is required there to prevent the
            // child processes from attaching to the parent console window, if one exists.
            // We need this in order to be able to send signals to one specific child process,
            // without affecting any others that may also be running in parallel.
            // https://github.com/Tyrrrz/CliWrap/issues/47
            CreateNoWindow = true,
        };

        // On Windows, BAT and CMD files are run by the command shell (cmd.exe), which reads the
        // command line again with its own syntax: characters like &, |, <, > and ^ act as operators,
        // and %VAR% is expanded even inside quotes. Escaping for argv alone lets an argument
        // inject commands, so the arguments are re-escaped for the shell instead.
        // https://github.com/Tyrrrz/CliWrap/issues/359
        if (OperatingSystem.IsWindows() && WindowsCmd.IsScriptFilePath(targetFilePath))
        {
            // System.Diagnostics.Process calls cmd.exe anyway, but make this explicit
            processStartInfo.FileName = WindowsCmd.FilePath;
            processStartInfo.Arguments = WindowsCmd.FormatArguments(targetFilePath, Arguments);
        }
        else
        {
            foreach (var arg in Arguments)
                processStartInfo.ArgumentList.Add(arg);
        }

#if NET11_0_OR_GREATER
        // Disable CA1416 because we're handling an exception that is thrown by the property setter
#pragma warning disable CA1416
        // Make sure the process doesn't outlive the current one, even if it's killed forcefully or crashes.
        // On unsupported platforms, we rely on the managed shutdown signal instead.
        try
        {
            processStartInfo.KillOnParentExit = true;
        }
        catch (PlatformNotSupportedException)
        {
            // Not supported on this platform
        }
#pragma warning restore CA1416
#endif

        // Set credentials
        try
        {
            // Disable CA1416 because we're handling an exception that is thrown by the property setters
#pragma warning disable CA1416
            if (Credentials.Domain is not null)
                processStartInfo.Domain = Credentials.Domain;

            if (Credentials.UserName is not null)
                processStartInfo.UserName = Credentials.UserName;

            if (Credentials.Password is not null)
                processStartInfo.Password = Credentials.Password.ToSecureString();

            if (Credentials.LoadUserProfile)
                processStartInfo.LoadUserProfile = Credentials.LoadUserProfile;
#pragma warning restore CA1416
        }
        catch (NotSupportedException ex)
        {
            throw new NotSupportedException(
                "Cannot start a process using the provided credentials. "
                    + "Setting custom domain, username, password, and/or loading the user profile is not supported on this platform.",
                ex
            );
        }

        // Set environment variables
        foreach (var (key, value) in EnvironmentVariables)
        {
            if (value is not null)
            {
                processStartInfo.Environment[key] = value;
            }
            else
            {
                // Null value means we should remove the variable
                // https://github.com/Tyrrrz/CliWrap/issues/109
                // https://github.com/dotnet/runtime/issues/34446
                processStartInfo.Environment.Remove(key);
            }
        }

        // Apply user-provided configuration
        if (configureProcessStartInfo is not null)
        {
            var isCmdScript =
                OperatingSystem.IsWindows() && WindowsCmd.IsScriptFilePath(targetFilePath);

            var originalArguments = processStartInfo.Arguments;

            if (processStartInfo.Arguments.Length == 0 && processStartInfo.ArgumentList.Count > 0)
            {
                processStartInfo.Arguments = ArgumentsBuilder.Serialize(
                    processStartInfo.ArgumentList
                );
            }

            var stringBaseline = processStartInfo.Arguments;
            var listBaseline = processStartInfo.ArgumentList.ToArray();

            configureProcessStartInfo(processStartInfo);

#if NETCOREAPP3_0_OR_GREATER || NETSTANDARD2_1_OR_GREATER
            // Note: an edit that reproduces the baseline exactly is indistinguishable from no
            // edit at all, because only the values can be compared (ArgumentList has no setter
            // and is not virtual, so mutations cannot be observed). The list wins in that case.
            var argumentsStringChanged = !string.Equals(
                processStartInfo.Arguments,
                stringBaseline,
                StringComparison.Ordinal
            );
            var argumentListChanged = !processStartInfo.ArgumentList.SequenceEqual(listBaseline);

            if (argumentsStringChanged && argumentListChanged)
            {
                throw new InvalidOperationException(
                    "The process start info callback cannot modify both Arguments and ArgumentList, "
                        + "because Process.Start() only accepts one of them. Modify only one."
                );
            }

            if (argumentsStringChanged)
            {
                if (isCmdScript)
                {
                    // For cmd.exe scripts the string is the whole command line, not an argv
                    // string, so it's used verbatim.
                    processStartInfo.ArgumentList.Clear();
                }
                else
                {
                    processStartInfo.ArgumentList.Clear();
                    foreach (var arg in ArgumentsBuilder.Split(processStartInfo.Arguments))
                        processStartInfo.ArgumentList.Add(arg);

                    processStartInfo.Arguments = string.Empty;
                }
            }
            else if (argumentListChanged)
            {
                if (isCmdScript)
                {
                    // The list is empty and unused on script targets: the arguments are inside
                    // the cmd.exe command line, so a list edit cannot be applied without
                    // regenerating it. Clearing the string here (the old behavior) would delete
                    // the "/c <script>" part and silently run a bare cmd.exe instead.
                    throw new InvalidOperationException(
                        "The process start info callback cannot modify ArgumentList for a .bat/.cmd "
                            + "target, because the script is invoked through a single cmd.exe "
                            + "command line that ArgumentList does not represent."
                    );
                }

                processStartInfo.Arguments = string.Empty;
            }
            else
            {
                processStartInfo.Arguments = originalArguments;
            }
#endif
        }

        return ExecuteAsync(
            processStartInfo,
            configureProcess,
            forcefulCancellationToken,
            gracefulCancellationToken
        );
    }

    /// <summary>
    /// Executes the command asynchronously.
    /// </summary>
    /// <remarks>
    /// This method can be awaited.
    /// </remarks>
    // TODO: (breaking change) use optional parameters and remove the other overload
    public CommandTask<CommandResult> ExecuteAsync(
        CancellationToken forcefulCancellationToken,
        CancellationToken gracefulCancellationToken
    ) =>
        ExecuteAsync(
            (Action<ProcessStartInfo>?)null,
            null,
            forcefulCancellationToken,
            gracefulCancellationToken
        );

    /// <inheritdoc cref="ExecuteAsync(CancellationToken, CancellationToken)" />
    public CommandTask<CommandResult> ExecuteAsync(CancellationToken cancellationToken = default) =>
        ExecuteAsync(cancellationToken, CancellationToken.None);
}
