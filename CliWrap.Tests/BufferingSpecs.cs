using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap.Buffered;

namespace CliWrap.Tests;

public class BufferingSpecs
{
    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_get_its_stdout(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["echo", "Hello stdout", "--target", "stdout"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello stdout");
        result.StandardError.Should().BeEmpty();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_get_its_stderr(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["echo", "Hello stderr", "--target", "stderr"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Should().BeEmpty();
        result.StandardError.Trim().Should().Be("Hello stderr");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_get_its_stdout_and_stderr(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["echo", "Hello stdout and stderr", "--target", "all"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello stdout and stderr");
        result.StandardError.Trim().Should().Be("Hello stdout and stderr");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_use_an_implicit_conversion_to_get_its_stdout(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["echo", "Hello stdout", "--target", "stdout"]);

        // Act
        string result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.Trim().Should().Be("Hello stdout");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_use_deconstruction_to_get_its_stdout_and_stderr(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["echo", "Hello stdout and stderr", "--target", "all"]);

        // Act
        var (exitCode, stdOut, stdErr) = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        exitCode.Should().Be(0);
        stdOut.Trim().Should().Be("Hello stdout and stderr");
        stdErr.Trim().Should().Be("Hello stdout and stderr");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_not_hang_on_large_stdout_and_stderr(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["generate text", "--target", "all", "--length", "100000"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Should().NotBeNullOrWhiteSpace();
        result.StandardError.Should().NotBeNullOrWhiteSpace();
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_cancel_it_immediately(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cts.CancelAsync();

        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]);

        // Act
        var act = async () => await cmd.ExecuteBufferedAsync(cts.Token);

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_cancel_it_after_a_delay(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(0.2));

        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]);

        // Act
        var act = async () => await cmd.ExecuteBufferedAsync(cts.Token);

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_and_cancel_it_gracefully_after_a_delay(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(TimeSpan.FromSeconds(0.2));

        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["sleep", "00:00:20"]);

        // Act
        var act = async () =>
            await cmd.ExecuteBufferedAsync(
                Encoding.Default,
                Encoding.Default,
                cancellationToken,
                cts.Token
            );

        // Assert
        (await act.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should()
            .Be(cts.Token);
    }
}
