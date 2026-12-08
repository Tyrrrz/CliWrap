using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap.EventStream;
using PowerKit.Extensions;

namespace CliWrap.Tests;

public class PullEventStreamSpecs
{
    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_as_a_pull_based_event_stream(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["generate text", "--target", "both", "--lines", "1000"]);

        var events = new List<CommandEvent>();

        // Act
        await foreach (var cmdEvent in cmd.ListenAsync(cancellationToken))
            events.Add(cmdEvent);

        // Assert
        events.OfType<StartedCommandEvent>().Should().ContainSingle();
        events.OfType<StartedCommandEvent>().Single().ProcessId.Should().NotBe(0);
        events.OfType<StandardOutputCommandEvent>().Should().HaveCount(1000);
        events.OfType<StandardErrorCommandEvent>().Should().HaveCount(1000);
        events.OfType<ExitedCommandEvent>().Should().ContainSingle();
        events.OfType<ExitedCommandEvent>().Single().ExitCode.Should().Be(0);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_as_a_pull_based_event_stream_and_not_hang_on_large_stdout_and_stderr(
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
        await foreach (var _ in cmd.ListenAsync(cancellationToken))
        {
            // Drain the stream, see if the test times out
        }
    }

    [Test, Timeout(15000)]
    [Arguments("00:00:00")]
    [Arguments("00:00:02")]
    public async Task I_can_execute_a_command_as_a_pull_based_event_stream_with_cancellation(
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
        {
            await foreach (var cmdEvent in cmd.ListenAsync(cts.Token))
            {
                if (cmdEvent is StartedCommandEvent startedEvent)
                {
                    processId = startedEvent.ProcessId;
                }
            }
        };

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);

        Process.IsRunning(processId).Should().BeFalse();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_as_a_pull_based_event_stream_with_graceful_cancellation(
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
        var task = Task.Run(
            async () =>
            {
                await foreach (
                    var cmdEvent in cmd.ListenAsync(
                        Encoding.Default,
                        Encoding.Default,
                        cancellationToken,
                        cts.Token
                    )
                )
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
                            readyTcs.SetResult();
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
                }
            },
            cancellationToken
        );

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

        Process.IsRunning(processId).Should().BeFalse();
        hasExitedGracefully.Should().BeTrue();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_as_a_pull_based_event_stream_with_cancellation_by_abandonment(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var processId = -1;

        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]);

        // Act
        await foreach (var cmdEvent in cmd.ListenAsync(cancellationToken))
        {
            if (cmdEvent is StartedCommandEvent startedEvent)
            {
                processId = startedEvent.ProcessId;
                break;
            }
        }

        // Assert
        Process.IsRunning(processId).Should().BeFalse();
    }
}
