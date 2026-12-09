using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap.Buffered;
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
    public async Task I_can_execute_a_command_and_it_gets_killed_when_the_current_process_exits(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        // The dummy spawns a child process, prints its ID, and exits without waiting for it.
        // KillOnParentExit is disabled to verify the managed shutdown handling on its own.
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments([
                "spawn",
                Dummy.Program.FilePath,
                "sleep",
                "00:00:20",
                "--no-kill-on-parent-exit",
            ]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        var childProcessId = int.Parse(result.StandardOutput.Trim(), CultureInfo.InvariantCulture);
        await WaitForExitAsync(childProcessId, cancellationToken);
    }

    [Test, Timeout(15000)]
    [ExcludeOn(OS.Windows)]
    public async Task I_can_execute_a_command_and_it_gets_killed_when_the_current_process_receives_SIGTERM(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var childProcessIdTcs = new TaskCompletionSource<int>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        // The dummy spawns a child process, prints its ID, and waits for it,
        // so that it's still running when the signal arrives.
        // KillOnParentExit is disabled to verify the managed shutdown handling on its own.
        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments([
                    "spawn",
                    Dummy.Program.FilePath,
                    "sleep",
                    "00:00:20",
                    "--wait",
                    "--no-kill-on-parent-exit",
                ])
                .WithValidation(CommandResultValidation.None)
            | PipeTarget.ToDelegate(line =>
                childProcessIdTcs.TrySetResult(int.Parse(line, CultureInfo.InvariantCulture))
            );

        var task = cmd.ExecuteAsync(cancellationToken);
        var childProcessId = await childProcessIdTcs.Task;

        // Act
        await Cli.Wrap("kill")
            .WithArguments(["-TERM", task.ProcessId.ToString(CultureInfo.InvariantCulture)])
            .ExecuteAsync(cancellationToken);

        await task;

        // Assert
        await WaitForExitAsync(childProcessId, cancellationToken);
    }

    [Test, Timeout(15000)]
    [RunOn(OS.Windows | OS.Linux)]
    public async Task I_can_execute_a_command_and_it_gets_killed_when_the_current_process_is_killed_forcefully(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var childProcessIdTcs = new TaskCompletionSource<int>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        // The dummy spawns a child process, prints its ID, and waits for it.
        // Managed shutdown handling can't run when the process is killed, so only KillOnParentExit can help here.
        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["spawn", Dummy.Program.FilePath, "sleep", "00:00:20", "--wait"])
                .WithValidation(CommandResultValidation.None)
            | PipeTarget.ToDelegate(line =>
                childProcessIdTcs.TrySetResult(int.Parse(line, CultureInfo.InvariantCulture))
            );

        var task = cmd.ExecuteAsync(cancellationToken);
        var childProcessId = await childProcessIdTcs.Task;

        // Act
        using (var parentProcess = Process.GetProcessById(task.ProcessId))
            parentProcess.Kill();

        await task;

        // Assert
        await WaitForExitAsync(childProcessId, cancellationToken);
    }

    // The kill signal is sent before the parent exits, but the OS may need a moment to tear the process down
    private static async Task WaitForExitAsync(int processId, CancellationToken cancellationToken)
    {
        Process process;
        try
        {
            process = Process.GetProcessById(processId);
        }
        catch (ArgumentException)
        {
            // The process has already exited
            return;
        }

        using (process)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken
            );
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));
            await process.WaitForExitAsync(timeoutCts.Token);
        }
    }
}
