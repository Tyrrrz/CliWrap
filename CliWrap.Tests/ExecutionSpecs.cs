using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap.Buffered;
using PowerKit;
using PowerKit.Extensions;
using TUnit.Core.Enums;

namespace CliWrap.Tests;

public class ExecutionSpecs
{
    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_get_its_exit_code(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath);

        // Act
        var result = await cmd.ExecuteAsync(cancellationToken);

        // Assert
        result.ExitCode.Should().Be(0);
        result.IsSuccess.Should().BeTrue();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_get_its_exit_code_via_an_implicit_conversion(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath);

        // Act
        var result = await cmd.ExecuteAsync(cancellationToken);

        // Assert
        ((int)result).Should().Be(0);
        ((bool)result).Should().BeTrue();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_get_its_execution_time(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath);

        // Act
        var result = await cmd.ExecuteAsync(cancellationToken);

        // Assert
        result.StartTime.Should().BeBefore(DateTimeOffset.Now);
        result.ExitTime.Should().BeAfter(result.StartTime);
        result.RunTime.Should().BeGreaterThan(TimeSpan.Zero);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_get_its_process_ID(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath);

        // Act
        var task = cmd.ExecuteAsync(cancellationToken);

        // Assert
        task.ProcessId.Should().NotBe(0);

        await task;
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_with_a_configured_awaiter(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath);

        // Act & assert
        await cmd.ExecuteAsync(cancellationToken).ConfigureAwait(false);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_with_custom_process_settings(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["exit", "1"])
            .WithValidation(CommandResultValidation.None);

        // Act
        var result = await cmd.ExecuteAsync(
            startInfo => startInfo.Arguments = "exit 13",
            process => process.PriorityBoostEnabled = false,
            cancellationToken
        );

        // Assert
        result.ExitCode.Should().Be(13);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_not_hang_on_large_stdout_and_stderr(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["generate binary", "--target", "both", "--length", "100000"]);

        // Act & assert
        await cmd.ExecuteAsync(cancellationToken);
    }

    [Test, Timeout(15000)]
    [Arguments("00:00:00")]
    [Arguments("00:00:02")]
    public async Task I_can_execute_a_command_with_cancellation(
        TimeSpan delay,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(delay);

        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]);

        // Act
        var task = cmd.ExecuteAsync(cts.Token);
        var act = async () => await task;

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);

        Process.IsRunning(task.ProcessId).Should().BeFalse();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_with_graceful_cancellation(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        var readyTcs = new TaskCompletionSource();
        var hasExitedGracefully = false;

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"])
            | PipeTarget.ToDelegate(line =>
            {
                if (line.Contains("Sleeping for", StringComparison.OrdinalIgnoreCase))
                    readyTcs.SetResult();
                else if (line.Contains("Canceled.", StringComparison.OrdinalIgnoreCase))
                    hasExitedGracefully = true;
            });

        // Act
        var task = cmd.ExecuteAsync(cancellationToken, cts.Token);

        // Wait for the command to initialize before sending the cancellation request.
        // Otherwise there's a risk of sending it before the command's graceful cancellation
        // wiring is ready, which would result in a forceful termination instead.
        await readyTcs.Task;
        await cts.CancelAsync();

        var act = async () => await task;

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);

        Process.IsRunning(task.ProcessId).Should().BeFalse();
        hasExitedGracefully.Should().BeTrue();
    }

    [Test, Timeout(15000)]
    // The path is parsed by cmd.exe when running a script on Windows, which treats these characters specially
    [RunOn(OS.Windows)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_a_target_file_path_that_contains_special_characters(
        bool isScript,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var originalFilePath = isScript ? Dummy.Program.ScriptFilePath : Dummy.Program.FilePath;

        using var dir = TempDirectory.Create();

        var targetDirPath = Path.Combine(dir.Path, "100%PATH% secret R&D (boring) files");
        Directory.Copy(Path.GetDirectoryName(originalFilePath), targetDirPath);

        var cmd = Cli.Wrap(Path.Combine(targetDirPath, Path.GetFileName(originalFilePath)))
            .WithArguments(["echo", "Hello world!"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test]
    public void I_can_try_to_execute_a_command_and_get_an_error_if_the_target_file_path_does_not_exist()
    {
        // Arrange
        var cmd = Cli.Wrap("I_do_not_exist.exe");

        // Act
        var act = () => cmd.ExecuteAsync();

        // Assert

        // Should throw synchronously
        // https://github.com/Tyrrrz/CliWrap/issues/139
        act.Should().Throw<Win32Exception>();
    }
}
