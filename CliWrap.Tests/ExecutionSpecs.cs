using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap.Tests.Utils;
using PowerKit.Extensions;

namespace CliWrap.Tests;

public class ExecutionSpecs
{
    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_get_its_exit_code_and_execution_time(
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
        result.RunTime.Should().BeGreaterThan(TimeSpan.Zero);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_use_an_implicit_conversion_to_get_its_exit_code(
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
    public async Task I_can_execute_a_command_and_get_its_associated_process_ID(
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
    public async Task I_can_execute_a_command_with_manually_configured_process_settings(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithValidation(CommandResultValidation.None);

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
            .WithArguments(["generate binary", "--target", "all", "--length", "100000"]);

        // Act & assert
        await cmd.ExecuteAsync(cancellationToken);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_not_hang_when_waiting_on_it_synchronously(
        CancellationToken cancellationToken
    )
    {
        // https://github.com/Tyrrrz/CliWrap/issues/352

        // Arrange

        // Hold stdin open until the execution has started, so that the command can't finish
        // before the execution reaches its first pending await.
        var stdInLockTcs = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        var cmd =
            PipeSource.Create(
                async (destination, cancellationToken) =>
                {
                    await stdInLockTcs.Task.ConfigureAwait(false);
                    await Task.Delay(50, cancellationToken);

                    await destination
                        .WriteAsync("Hello world!"u8.ToArray(), cancellationToken)
                        .ConfigureAwait(false);
                }
            ) | Cli.Wrap(Dummy.Program.FilePath).WithArguments("echo stdin");

        // Simulate a UI thread that blocks on async work: callbacks posted to its context never run
        var isCompleted = false;
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(
                new NonPumpingSynchronizationContext()
            );

            var task = cmd.ExecuteAsync(cancellationToken).Task;
            stdInLockTcs.TrySetResult();

            isCompleted = task.Wait(TimeSpan.FromSeconds(10));
        });

        // Act
        thread.Start();
        await Task.Run(thread.Join, cancellationToken);

        // Assert
        thread.IsAlive.Should().BeFalse();
        isCompleted.Should().BeTrue();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_cancel_it_immediately(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cts.CancelAsync();

        var stdOutBuffer = new StringBuilder();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]) | stdOutBuffer;

        // Act
        var task = cmd.ExecuteAsync(cts.Token);
        var act = async () => await task;

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);

        Process.IsRunning(task.ProcessId).Should().BeFalse();
        stdOutBuffer.ToString().Should().NotContain("Done.");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_cancel_it_after_a_delay(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(0.2));

        var stdOutBuffer = new StringBuilder();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]) | stdOutBuffer;

        // Act
        var task = cmd.ExecuteAsync(cts.Token);
        var act = async () => await task;

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);

        Process.IsRunning(task.ProcessId).Should().BeFalse();
        stdOutBuffer.ToString().Should().NotContain("Done.");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_cancel_it_gracefully_after_a_delay(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var stdOutBuffer = new StringBuilder();

        var cmd =
            Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"])
            | PipeTarget.Merge(
                PipeTarget.ToDelegate(line =>
                {
                    if (line.Contains("Sleeping for", StringComparison.OrdinalIgnoreCase))
                        cts.CancelAfter(TimeSpan.FromSeconds(0.2));
                }),
                PipeTarget.ToStringBuilder(stdOutBuffer)
            );

        // Act
        var task = cmd.ExecuteAsync(cancellationToken, cts.Token);
        var act = async () => await task;

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);

        Process.IsRunning(task.ProcessId).Should().BeFalse();
        stdOutBuffer.ToString().Should().Contain("Canceled.").And.NotContain("Done.");
    }

    [Test]
    public void I_can_try_to_execute_a_command_and_get_an_error_if_the_target_file_does_not_exist()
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
