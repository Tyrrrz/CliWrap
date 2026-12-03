using System;
using System.Collections.Generic;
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
    public async Task I_can_execute_a_command_with_a_custom_working_directory(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var dir = TempDirectory.Create();

        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments("cwd")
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
        var env = new Dictionary<string, string?> { ["foo"] = "bar", ["hello"] = "world" };

        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(["env", "foo", "hello"])
            .WithEnvironmentVariables(env);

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
        var key = Guid.NewGuid();
        var variableToKeep = $"CLIWRAP_TEST_KEEP_{key}";
        var variableToOverwrite = $"CLIWRAP_TEST_OVERWRITE_{key}";
        var variableToUnset = $"CLIWRAP_TEST_UNSET_{key}";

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
