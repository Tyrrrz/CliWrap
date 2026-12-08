using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap.Buffered;
using PowerKit.Extensions;

namespace CliWrap.Tests;

public class CaptureSpecs
{
    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_capture_its_stdout(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["echo", "Hello from stdout", "--target", "stdout"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello from stdout");
        result.StandardError.Should().BeEmpty();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_capture_its_stdout_via_an_implicit_conversion(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["echo", "Hello from stdout", "--target", "stdout"]);

        // Act
        string result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.Trim().Should().Be("Hello from stdout");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_capture_its_stderr(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["echo", "Hello from stderr", "--target", "stderr"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Should().BeEmpty();
        result.StandardError.Trim().Should().Be("Hello from stderr");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_capture_its_stdout_and_stderr(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["echo", "Hello from stdout and stderr", "--target", "both"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello from stdout and stderr");
        result.StandardError.Trim().Should().Be("Hello from stdout and stderr");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_capture_its_stdout_and_stderr_via_deconstruction(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["echo", "Hello from stdout and stderr", "--target", "both"]);

        // Act
        var (exitCode, stdOut, stdErr) = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        exitCode.Should().Be(0);
        stdOut.Trim().Should().Be("Hello from stdout and stderr");
        stdErr.Trim().Should().Be("Hello from stdout and stderr");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_capture_its_stdout_and_stderr_without_hanging_on_large_output(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["generate text", "--target", "both", "--length", "100000"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Should().NotBeNullOrWhiteSpace();
        result.StandardError.Should().NotBeNullOrWhiteSpace();
    }

    [Test, Timeout(15000)]
    [Arguments("00:00:00")]
    [Arguments("00:00:02")]
    public async Task I_can_execute_a_command_and_capture_its_stdout_and_stderr_with_cancellation(
        TimeSpan delay,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(delay);

        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]);

        // Act
        var task = cmd.ExecuteBufferedAsync(cts.Token);
        var act = async () => await task;

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);

        Process.IsRunning(task.ProcessId).Should().BeFalse();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_capture_its_stdout_and_stderr_with_graceful_cancellation(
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
        var task = cmd.ExecuteBufferedAsync(
            Encoding.Default,
            Encoding.Default,
            cancellationToken,
            cts.Token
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

        Process.IsRunning(task.ProcessId).Should().BeFalse();
        hasExitedGracefully.Should().BeTrue();
    }
}
