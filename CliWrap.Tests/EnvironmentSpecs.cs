using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap.Buffered;
using CliWrap.Tests.Utils.Extensions;
using PowerKit;
using PowerKit.Extensions;

namespace CliWrap.Tests;

public class EnvironmentSpecs
{
    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_with_the_specified_working_directory(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var dir = TempDirectory.Create();

        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments("pwd")
            .WithWorkingDirectory(dir.Path);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        Path.GetFullPath(
                result
                    .StandardOutput.Trim()
                    // macOS symlinks /tmp to /private/tmp
                    .TrimPrefix("/private")
            )
            .Should()
            .Be(Path.GetFullPath(dir.Path));
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_with_additional_environment_variables(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["env", "foo", "hello"])
            .WithEnvironmentVariables(env => env.Set("foo", "bar").Set("hello", "world"));

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Should().ConsistOfLines("bar", "world");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_with_some_environment_variables_overwritten(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var salt = Guid.NewGuid();
        var variableToKeep = $"CLIWRAP_TEST_KEEP_{salt}";
        var variableToOverwrite = $"CLIWRAP_TEST_OVERWRITE_{salt}";
        var variableToUnset = $"CLIWRAP_TEST_UNSET_{salt}";

        using (Environment.SetTempEnvironmentVariable(variableToKeep, "keep")) // will be left unchanged
        using (Environment.SetTempEnvironmentVariable(variableToOverwrite, "overwrite")) // will be overwritten
        using (Environment.SetTempEnvironmentVariable(variableToUnset, "unset")) // will be unset
        {
            var cmd = Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["env", variableToKeep, variableToOverwrite, variableToUnset])
                .WithEnvironmentVariables(e =>
                    e.Set(variableToOverwrite, "overwritten").Set(variableToUnset, null)
                );

            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Should().ConsistOfLines("keep", "overwritten");
        }
    }
}
