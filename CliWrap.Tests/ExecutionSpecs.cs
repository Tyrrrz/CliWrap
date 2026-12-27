using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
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

        var processId = 0;

        // Act
        var task = cmd.ExecuteAsync(
            startInfo => startInfo.Arguments = "exit 13",
            process => processId = process.Id,
            cancellationToken
        );

        var result = await task;

        // Assert
        result.ExitCode.Should().Be(13);
        processId.Should().Be(task.ProcessId);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_with_custom_process_settings_when_arguments_are_empty(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithValidation(CommandResultValidation.None);

        // Act
        var result = await cmd.ExecuteAsync(
            startInfo => startInfo.Arguments = "exit 13",
            forcefulCancellationToken: cancellationToken
        );

        // Assert
        result.ExitCode.Should().Be(13);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_with_custom_process_settings_using_argument_list(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithValidation(CommandResultValidation.None);

        // Act
        var result = await cmd.ExecuteAsync(
            startInfo =>
            {
                startInfo.ArgumentList.Add("exit");
                startInfo.ArgumentList.Add("13");
            },
            forcefulCancellationToken: cancellationToken
        );

        // Assert
        result.ExitCode.Should().Be(13);
    }

    [Test, Timeout(15000)]
    public async Task I_can_clear_the_arguments_with_a_custom_process_settings_callback(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["exit", "1"])
            .WithValidation(CommandResultValidation.None);

        // Act
        var result = await cmd.ExecuteAsync(
            startInfo => startInfo.Arguments = string.Empty,
            forcefulCancellationToken: cancellationToken
        );

        // Assert
        result.ExitCode.Should().Be(0);
    }

    [Test, Timeout(15000)]
    public async Task I_can_leave_the_arguments_intact_with_a_no_op_custom_process_settings_callback(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["exit", "13"])
            .WithValidation(CommandResultValidation.None);

        // Act
        var result = await cmd.ExecuteAsync(
            startInfo => startInfo.Arguments = startInfo.Arguments,
            forcefulCancellationToken: cancellationToken
        );

        // Assert
        result.ExitCode.Should().Be(13);
    }

    [Test, Timeout(15000)]
    public async Task I_can_clear_the_arguments_with_a_custom_process_settings_callback_using_argument_list(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["exit", "1"])
            .WithValidation(CommandResultValidation.None);

        // Act
        var result = await cmd.ExecuteAsync(
            startInfo => startInfo.ArgumentList.Clear(),
            forcefulCancellationToken: cancellationToken
        );

        // Assert
        result.ExitCode.Should().Be(0);
    }

    [Test, Timeout(15000)]
    public async Task I_cannot_modify_both_arguments_and_argument_list_with_a_custom_process_settings_callback(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["exit", "1"])
            .WithValidation(CommandResultValidation.None);

        // Act
        var act = async () =>
            await cmd.ExecuteAsync(
                startInfo =>
                {
                    startInfo.Arguments = "exit 13";
                    startInfo.ArgumentList.Add("exit");
                    startInfo.ArgumentList.Add("13");
                },
                forcefulCancellationToken: cancellationToken
            );

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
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
    public async Task I_can_execute_a_command_and_have_its_process_killed_if_the_current_process_exits(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var childProcessIdTcs = new TaskCompletionSource<int>();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments([
                    "exec",
                    // Without waiting, the process exits immediately, taking down its newly spawned child
                    "--wait",
                    "false",
                    "--",
                    Dummy.Program.FilePath,
                    "sleep",
                    "00:00:20",
                ])
            | PipeTarget.ToDelegate(line =>
                childProcessIdTcs.TrySetResult(int.Parse(line, CultureInfo.InvariantCulture))
            );

        // Act
        await cmd.ExecuteAsync(cancellationToken);
        var childProcessId = await childProcessIdTcs.Task;

        // If it finishes within the time out, it means the child process has been killed
        await Task.DelayUntil(() => !Process.IsRunning(childProcessId), cancellationToken);
    }

    [Test, Timeout(15000)]
    // Currently, this is only supported on .NET 11+ on Windows and Linux via ProcessStartInfo.KillOnParentExit
    [RunOn(OS.Windows | OS.Linux)]
    public async Task I_can_execute_a_command_and_have_its_process_killed_if_the_current_process_gets_killed(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var childProcessIdTcs = new TaskCompletionSource<int>();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["exec", "--", Dummy.Program.FilePath, "sleep", "00:00:20"])
            | PipeTarget.ToDelegate(line =>
                childProcessIdTcs.TrySetResult(int.Parse(line, CultureInfo.InvariantCulture))
            );

        // Act
        var task = cmd.ExecuteAsync(cancellationToken);

        var childProcessId = await childProcessIdTcs.Task;

        using var process = Process.GetProcessById(task.ProcessId);
        process.Kill(false);

        try
        {
            await task;
        }
        catch
        {
            // Swallow exceptions, they are irrelevant here
        }

        // If it finishes within the time out, it means the child process has been killed
        await Task.DelayUntil(() => !Process.IsRunning(childProcessId), cancellationToken);
    }
}
