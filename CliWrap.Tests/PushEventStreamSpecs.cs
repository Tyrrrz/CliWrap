using System;
using System.Diagnostics;
using System.Linq;
using System.Reactive.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap.EventStream;
using PowerKit.Extensions;

namespace CliWrap.Tests;

public class PushEventStreamSpecs
{
    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_as_a_push_based_event_stream(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["generate text", "--target", "both", "--lines", "1000"]);

        // Act
        var events = await cmd.Observe(cancellationToken).ToArray();

        // Assert
        events.OfType<StartedCommandEvent>().Should().ContainSingle();
        events.OfType<StartedCommandEvent>().Single().ProcessId.Should().NotBe(0);
        events.OfType<StandardOutputCommandEvent>().Should().HaveCount(1000);
        events.OfType<StandardErrorCommandEvent>().Should().HaveCount(1000);
        events.OfType<ExitedCommandEvent>().Should().ContainSingle();
        events.OfType<ExitedCommandEvent>().Single().ExitCode.Should().Be(0);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_as_a_push_based_event_stream_and_not_hang_on_large_stdout_and_stderr(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments([
                "generate text",
                "--target",
                "both",
                "--length",
                "10000000",
                "--lines",
                "1000",
            ]);

        // Act & assert
        await cmd.Observe(cancellationToken).ForEachAsync(_ => { });
    }

    [Test, Timeout(15000)]
    [Arguments("00:00:00")]
    [Arguments("00:00:02")]
    public async Task I_can_execute_a_command_as_a_push_based_event_stream_with_cancellation(
        TimeSpan delay,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(delay);

        var processId = -1;

        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]);

        // Act
        var act = async () =>
            await cmd.Observe(cts.Token)
                .ForEachAsync(
                    cmdEvent =>
                    {
                        if (cmdEvent is StartedCommandEvent startedEvent)
                        {
                            processId = startedEvent.ProcessId;
                        }
                    },
                    cancellationToken
                );

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);

        Process.IsRunning(processId).Should().BeFalse();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_as_a_push_based_event_stream_with_graceful_cancellation(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        var processId = -1;
        var readyTcs = new TaskCompletionSource();
        var hasExitedGracefully = false;

        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]);

        // Act
        var task = cmd.Observe(Encoding.Default, Encoding.Default, cancellationToken, cts.Token)
            .ForEachAsync(
                cmdEvent =>
                {
                    if (cmdEvent is StartedCommandEvent startedEvent)
                    {
                        processId = startedEvent.ProcessId;
                    }
                    else if (cmdEvent is StandardOutputCommandEvent stdOutEvent)
                    {
                        if (
                            stdOutEvent.Text.Contains(
                                "Sleeping for",
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        {
                            readyTcs.TrySetResult();
                        }
                        else if (
                            stdOutEvent.Text.Contains(
                                "Canceled.",
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        {
                            hasExitedGracefully = true;
                        }
                    }
                },
                cancellationToken
            );

        // Wait for the command to initialize before sending the cancellation request.
        // Otherwise there's a risk of sending it before the command's graceful cancellation
        // wiring is ready, which would result in a forceful termination instead.
        await readyTcs.Task.WaitAsync(cancellationToken);
        await cts.CancelAsync();

        var act = async () => await task;

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);

        Process.IsRunning(processId).Should().BeFalse();
        hasExitedGracefully.Should().BeTrue();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_as_a_push_based_event_stream_with_cancellation_by_unsubscription(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]);

        // Act
        var startedEvent = await cmd.Observe(cancellationToken)
            .OfType<StartedCommandEvent>()
            .FirstAsync();

        // Process termination happens asynchronously, so we have to poll for it
        await Task.DelayUntil(() => !Process.IsRunning(startedEvent.ProcessId), cancellationToken);

        // Assert
        Process.IsRunning(startedEvent.ProcessId).Should().BeFalse();
    }
}
