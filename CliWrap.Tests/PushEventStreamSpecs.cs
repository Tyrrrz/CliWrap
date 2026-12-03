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
    public async Task I_can_execute_a_command_as_an_event_stream(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["generate text", "--target", "all", "--lines", "1000"]);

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
    public async Task I_can_execute_a_command_as_an_event_stream_and_unsubscribe_from_it_early(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["generate text", "--target", "all", "--lines", "1000"]);

        // Act
        var events = await cmd.Observe(cancellationToken).Take(10).ToArray();

        // Assert
        events.Should().HaveCount(10);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_as_an_event_stream_and_not_hang_on_large_stdout_and_stderr(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments([
                "generate text",
                "--target",
                "all",
                "--length",
                "10000000",
                "--lines",
                "1000",
            ]);

        // Act & assert
        await cmd.Observe(cancellationToken).ToArray();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_as_an_event_stream_and_not_hang_on_large_stdout_and_stderr_if_I_unsubscribe_from_it_early(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments([
                "generate text",
                "--target",
                "all",
                "--length",
                "10000000",
                "--lines",
                "1000",
            ]);

        // Act
        var events = await cmd.Observe(cancellationToken).Take(10).ToArray();

        // Assert
        events.Should().HaveCount(10);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_as_an_event_stream_and_cancel_it_by_unsubscribing_from_it(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]);

        // Act
        var startedEvent = await cmd.Observe(cancellationToken)
            .OfType<StartedCommandEvent>()
            .FirstAsync();

        // Assert
        try
        {
            // The observable returns synchronously but the process gets terminated asynchronously
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var process = Process.GetProcessById(startedEvent.ProcessId);
            await process.WaitForExitAsync(cts.Token);
        }
        catch { }

        Process.IsRunning(startedEvent.ProcessId).Should().BeFalse();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_as_an_event_stream_and_cancel_it_immediately(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cts.CancelAsync();

        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]);

        // Act
        var act = async () =>
            await cmd.Observe(cts.Token)
                .ForEachAsync(
                    cmdEvent =>
                    {
                        if (cmdEvent is StandardOutputCommandEvent stdOutEvent)
                            stdOutEvent.Text.Should().NotContain("Done.");
                    },
                    cancellationToken
                );

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_as_an_event_stream_and_cancel_it_after_a_delay(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(0.2));

        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]);

        // Act
        var act = async () =>
            await cmd.Observe(cts.Token)
                .ForEachAsync(
                    cmdEvent =>
                    {
                        if (cmdEvent is StandardOutputCommandEvent stdOutEvent)
                            stdOutEvent.Text.Should().NotContain("Done.");
                    },
                    cancellationToken
                );

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_as_an_event_stream_and_cancel_it_gracefully_after_a_delay(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(TimeSpan.FromSeconds(0.2));

        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]);

        // Act
        var act = async () =>
            await cmd.Observe(Encoding.Default, Encoding.Default, cancellationToken, cts.Token)
                .ForEachAsync(
                    cmdEvent =>
                    {
                        if (cmdEvent is StandardOutputCommandEvent stdOutEvent)
                            stdOutEvent.Text.Should().NotContain("Done.");
                    },
                    cancellationToken
                );

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);
    }
}
