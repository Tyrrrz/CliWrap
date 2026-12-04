using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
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
    // System.Diagnostics.Process already resolves the full path by itself, but it naively assumes that the file
    // is an executable if the extension is omitted. On Windows, BAT and CMD files may also be valid targets.
    // In practice, it means that Process.Start("foo") will work if it's an EXE file, but will fail if it's a
    // BAT or CMD file, even if it's on the PATH. If the extension is specified, it will work in both cases.
    // A script path is also fully qualified because a script is started by cmd.exe, which looks for a
    // relative path in the working directory of the command and not in the current directory of this process.
    internal string GetFullyQualifiedTargetFilePath()
    {
        // Currently, we only need this workaround for script files on Windows, so short-circuit
        // if we are on a different platform.
        if (!OperatingSystem.IsWindows())
        {
            return TargetFilePath;
        }

        // System.Diagnostics.Process trims the file name and, if it's in quotes, starts the file inside
        // them, so the same is done here, or the whitespace and quotes would hide the extension of a script.
        var trimmedFilePath = TargetFilePath.Trim();
        var targetFilePath =
            trimmedFilePath.Length >= 2
            && trimmedFilePath[0] == '"'
            && trimmedFilePath[trimmedFilePath.Length - 1] == '"'
                ? trimmedFilePath.Substring(1, trimmedFilePath.Length - 2)
                : trimmedFilePath;

        // Path.GetFullPath(...) also drops the trailing dots and spaces that Windows ignores in file names,
        // so "forward.cmd. " comes back as "forward.cmd" and is recognized as a script.
        if (Path.IsPathFullyQualified(targetFilePath))
        {
            return Path.GetFullPath(targetFilePath);
        }

        var hasExtension = !string.IsNullOrWhiteSpace(Path.GetExtension(targetFilePath));

        if (hasExtension)
        {
            // Leave any other file with an extension to the native search, which also covers
            // the system directories before PATH, so "whoami.exe" still runs the system one.
            if (!IsCmdScript(targetFilePath))
            {
                return TargetFilePath;
            }

            // A path with a directory in it is relative to the current directory, and to nothing else
            if (
                !string.Equals(
                    Path.GetFileName(targetFilePath),
                    targetFilePath,
                    StringComparison.Ordinal
                )
            )
            {
                return Path.GetFullPath(targetFilePath);
            }
        }

        static IEnumerable<string> GetProbeDirectoryPaths()
        {
            // Implementation reference:
            // https://github.com/dotnet/runtime/blob/9a50493f9f1125fda5e2212b9d6718bc7cdbc5c0/src/libraries/System.Diagnostics.Process/src/System/Diagnostics/Process.Unix.cs#L686-L728
            // MIT License, .NET Foundation

            // Executable directory
            if (
                Environment.ProcessPath?.NullIfWhiteSpace() is { } processPath
                && Path.GetDirectoryName(processPath)?.NullIfWhiteSpace() is { } processDirPath
            )
            {
                yield return processDirPath;
            }

            // Working directory
            yield return Directory.GetCurrentDirectory();

            // Directories on the PATH
            if (Environment.GetEnvironmentVariable("PATH")?.Split(Path.PathSeparator) is { } paths)
            {
                foreach (var path in paths)
                    yield return path;
            }
        }

        var resolvedFilePath = (
            from probeDirPath in GetProbeDirectoryPaths()
            where Directory.Exists(probeDirPath)
            select Path.Combine(probeDirPath, targetFilePath) into baseFilePath
            from filePath in hasExtension
                ? new[] { baseFilePath }
                : new[] { "exe", "cmd", "bat" }.Select(e => Path.ChangeExtension(baseFilePath, e))
            select filePath
        ).FirstOrDefault(File.Exists);

        // If the file can't be found, leave the path as is and let the process fail to start
        return resolvedFilePath is not null ? Path.GetFullPath(resolvedFilePath) : TargetFilePath;
    }

    // On Windows, BAT and CMD files are run by the command shell (cmd.exe), which reads the
    // command line again with its own syntax: characters like &, |, <, > and ^ act as operators,
    // and %VAR% is expanded even inside quotes. Escaping for argv alone lets an argument
    // inject commands, so the arguments are re-escaped for the shell instead.
    // https://github.com/Tyrrrz/CliWrap/issues/359
    private static bool IsCmdScript(string filePath)
    {
        if (!OperatingSystem.IsWindows())
            return false;

        // Windows ignores trailing dots and spaces in a file name, so "forward.cmd. " still runs
        // forward.cmd. The path is normally fully qualified (and so normalized) by now, but the
        // check doesn't rely on it.
        var extension = Path.GetExtension(filePath.TrimEnd('.', ' '));

        return string.Equals(extension, ".bat", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".cmd", StringComparison.OrdinalIgnoreCase);
    }

    private static string GetCmdFilePath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");

    // Runs the script through the shell explicitly, as Rust does, instead of leaving it to
    // CreateProcess (which runs "cmd.exe /c" with the user's settings):
    // /e:ON keeps command extensions on, which the %cd:~,% escape relies on;
    // /v:OFF turns delayed expansion off, so !VAR! is not expanded even if the registry enables it;
    // /d skips the AutoRun commands set in the registry.
    private static string GetCmdArgumentsForScript(string scriptFilePath, string arguments)
    {
        // The script path goes through the same escaping as the arguments, because cmd.exe
        // expands %VAR% in it too (a directory can be named "100%PATH%"). It's always quoted,
        // even when it has no special characters, so that cmd.exe reads it as a single file
        // path and not, for example, as an @-prefixed command. A Windows file name can't
        // contain a quote, so the quotes can't be broken out of.
        var command = new ArgumentsBuilder()
            .Add(EscapeArgumentForCmd(scriptFilePath, true), false)
            .Add(SplitCommandLine(arguments).Select(a => EscapeArgumentForCmd(a)), false)
            .Build();

        // The command after /c is wrapped in one more pair of quotes, which may look redundant.
        // When the text after /c starts with a quote, cmd.exe decides whether to keep the quotes
        // as they are or to remove the first and the last quote of the whole line. It only keeps
        // them if there are exactly two quotes, with whitespace and no special characters
        // (&<>()@^|) between them, and the text between them is the name of an executable file
        // (see "cmd /?").
        // Escaped arguments usually break those conditions, and then, without the extra pair,
        // cmd.exe would remove the opening quote of the script path and the closing quote of
        // the last argument. The extra pair makes the stripping always land on itself.
        // This is why ArgumentsBuilder.Escape(...) can't be used here: it would turn these
        // quotes into \", but cmd.exe doesn't treat backslash as an escape character.
        return new ArgumentsBuilder()
            .Add("/e:ON")
            .Add("/v:OFF")
            .Add("/d")
            .Add("/c")
            .Add($"\"{command}\"", false)
            .Build();
    }

    private static string EscapeArgumentForCmd(string argument, bool forceQuotes = false)
    {
        // Implementation reference (the fix for CVE-2024-24576):
        // https://github.com/rust-lang/rust/blob/1.77.2/library/std/src/sys/pal/windows/args.rs#L280-L345
        // MIT License, The Rust Project Developers

        static bool NeedsQuotes(string argument)
        {
            // An empty argument would vanish, and a trailing backslash would escape a closing
            // quote the script adds itself (e.g. "%~1").
            if (argument.Length == 0 || argument[argument.Length - 1] == '\\')
                return true;

            // Rather than listing every character the shell treats specially, assume that
            // any ASCII symbol needs quoting unless it's known to be safe.
            foreach (var c in argument)
            {
                if (char.IsControl(c))
                    return true;

                if (c <= 0x7F && !char.IsLetterOrDigit(c) && "#$*+-./:?@\\_".IndexOf(c) < 0)
                    return true;
            }

            return false;
        }

        var buffer = new StringBuilder();

        var quote = forceQuotes || NeedsQuotes(argument);
        if (quote)
            buffer.Append('"');

        // Every character, including each backslash, is appended once at the end of the loop.
        // So to double a run of N backslashes (needed only right before a quote, where the C
        // runtime reads 2N backslashes as N literal ones), it's enough to add N more.
        var backslashCount = 0;
        foreach (var c in argument)
        {
            if (c == '\\')
            {
                backslashCount++;
            }
            else
            {
                if (c == '"')
                {
                    // Double the backslashes before an inner quote (N already appended + N here),
                    // then double the quote: the shell has no escape character inside quotes,
                    // but a doubled quote keeps it inside the quoted section and still reads
                    // as one quote in argv.
                    buffer.Append('\\', backslashCount).Append('"');
                }
                else if (c is '%' or '\r')
                {
                    // %cd:~,% expands to an empty substring of the current directory,
                    // which keeps the shell from expanding a %VAR% that follows.
                    buffer.Append("%%cd:~,");
                }

                backslashCount = 0;
            }

            buffer.Append(c);
        }

        // Same before the closing quote: the trailing backslashes are already appended once
        if (quote)
            buffer.Append('\\', backslashCount).Append('"');

        return buffer.ToString();
    }

    // Splits a command line into arguments the way the C runtime does (and the way
    // ArgumentsBuilder.Escape(...) expects them to be read back).
    // https://learn.microsoft.com/cpp/c-language/parsing-c-command-line-arguments
    private static IEnumerable<string> SplitCommandLine(string commandLine)
    {
        var buffer = new StringBuilder();
        var inArgument = false;
        var inQuotes = false;

        for (var i = 0; i < commandLine.Length; i++)
        {
            var c = commandLine[i];

            if (c == '\\')
            {
                var backslashCount = 1;
                while (i + 1 < commandLine.Length && commandLine[i + 1] == '\\')
                {
                    backslashCount++;
                    i++;
                }

                inArgument = true;

                if (i + 1 < commandLine.Length && commandLine[i + 1] == '"')
                {
                    // 2n backslashes and a quote: n backslashes, and the quote is a delimiter.
                    // 2n+1 backslashes and a quote: n backslashes and a literal quote.
                    buffer.Append('\\', backslashCount / 2);
                    if (backslashCount % 2 == 1)
                    {
                        buffer.Append('"');
                        i++;
                    }
                }
                else
                {
                    buffer.Append('\\', backslashCount);
                }
            }
            else if (c == '"')
            {
                inArgument = true;

                // A doubled quote inside a quoted section is a literal quote.
                if (inQuotes && i + 1 < commandLine.Length && commandLine[i + 1] == '"')
                {
                    buffer.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            // Only space and tab separate arguments for the C runtime: other whitespace,
            // like a non-breaking space, stays part of the argument.
            else if (c is ' ' or '\t' && !inQuotes)
            {
                if (inArgument)
                {
                    yield return buffer.ToString();
                    buffer.Clear();
                    inArgument = false;
                }
            }
            else
            {
                inArgument = true;
                buffer.Append(c);
            }
        }

        if (inArgument)
            yield return buffer.ToString();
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
        // for example by the consumer-provided pipes, or if the current process is shutting down.
        // This ensures that the underlying process never outlives the execution of this method
        // or the current process, which are both among CliWrap's guarantees.
        using var forcefulCancellationOrPanicCts = CancellationTokenSource.CreateLinkedTokenSource(
            forcefulCancellationToken,
            ShutdownSignal.Token
        );

        // Used to trigger cancellation of the stdin pipe also when the process exits. The process may
        // exit without fully consuming all of the stdin data, so we want to avoid waiting for the
        // pipe to finish if there's nothing reading from it anymore.
        using var forcefulCancellationOrPanicOrExitCts =
            CancellationTokenSource.CreateLinkedTokenSource(forcefulCancellationOrPanicCts.Token);

        // Kill the process when forceful termination (via cancellation or panic) is requested
        await using var _1 = forcefulCancellationOrPanicCts
            .Token.Register(() => process.TryKill())
            .ToAsyncDisposable();

        // Send an interrupt signal to the process when graceful termination is requested
        await using var _2 = gracefulCancellationToken
            .Register(() => process.TryInterrupt())
            .ToAsyncDisposable();

        // Start piping streams in the background. In the event that any of the tasks fail,
        // the corresponding standard stream(s) will be closed, so there is no risk of a deadlock.
        // Output and error streams may legally outlive the process, so we don't cancel them on exit.
        var stdInTask = PipeStandardInputAsync(process, forcefulCancellationOrPanicOrExitCts.Token);
        var stdOutTask = PipeStandardOutputAsync(process, forcefulCancellationOrPanicCts.Token);
        var stdErrTask = PipeStandardErrorAsync(process, forcefulCancellationOrPanicCts.Token);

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
                    await forcefulCancellationOrPanicOrExitCts.CancelAsync().ConfigureAwait(false);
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
                    await forcefulCancellationOrPanicCts.CancelAsync().ConfigureAwait(false);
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
            when (ex.CancellationToken == forcefulCancellationOrPanicCts.Token
                || ex.CancellationToken == forcefulCancellationOrPanicOrExitCts.Token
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
                {TargetFilePath} {Arguments}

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
        var targetFilePath = GetFullyQualifiedTargetFilePath();
        var isCmdScript = IsCmdScript(targetFilePath);

        var processStartInfo = new ProcessStartInfo
        {
            FileName = isCmdScript ? GetCmdFilePath() : targetFilePath,
            Arguments = isCmdScript
                ? GetCmdArgumentsForScript(targetFilePath, Arguments)
                : Arguments,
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

#if NET11_0_OR_GREATER
        // Make sure the process doesn't outlive the current one, even if it's killed forcefully or crashes.
        // On other targets and platforms, we rely on the managed shutdown signal instead (see ShutdownSignal).
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsAndroid())
            processStartInfo.KillOnParentExit = true;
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
        configureProcessStartInfo?.Invoke(processStartInfo);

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
