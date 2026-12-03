using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap.Buffered;
using CliWrap.Exceptions;

namespace CliWrap.Tests;

public class ValidationSpecs
{
    [Test, Timeout(15000)]
    public async Task I_can_try_to_execute_a_command_and_get_an_error_if_it_returns_a_non_zero_exit_code(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["exit", "1"]);

        // Act
        var act = async () => await cmd.ExecuteAsync(cancellationToken);

        // Assert
        var ex = (await act.Should().ThrowAsync<CommandExecutionException>()).Which;
        ex.ExitCode.Should().Be(1);
        ex.Command.Should().BeEquivalentTo(cmd);

        TestContext.Current.OutputWriter.WriteLine(ex.ToString());
    }

    [Test, Timeout(15000)]
    public async Task I_can_try_to_execute_a_command_with_buffering_and_get_a_detailed_error_if_it_returns_a_non_zero_exit_code(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["exit", "1"]);

        // Act
        var act = async () => await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        var ex = (await act.Should().ThrowAsync<CommandExecutionException>()).Which;
        ex.Message.Should().Contain("Exit code set to 1"); // expected stderr
        ex.ExitCode.Should().Be(1);
        ex.Command.Should().BeEquivalentTo(cmd);

        TestContext.Current.OutputWriter.WriteLine(ex.ToString());
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_without_validating_the_exit_code(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["exit", "1"])
            .WithValidation(CommandResultValidation.None);

        // Act
        var result = await cmd.ExecuteAsync(cancellationToken);

        // Assert
        result.ExitCode.Should().Be(1);
        result.IsSuccess.Should().BeFalse();
    }
}
