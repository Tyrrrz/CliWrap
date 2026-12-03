using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap.Buffered;
using CliWrap.Tests.Utils.Extensions;
using PowerKit;

namespace CliWrap.Tests;

// Tests that change the process-wide PATH must not run in parallel with each other
[NotInParallel("PATH mutation")]
public class PathResolutionSpecs
{
    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_an_executable_using_its_short_name(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap("dotnet").WithArguments("--version");

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.StandardOutput.Trim().Should().MatchRegex(@"^\d+\.\d+\.\d+$");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_a_script_using_its_short_name(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Path resolution for scripts is only required on Windows."
        );

        // Arrange
        using var dir = TempDirectory.Create();
        await File.WriteAllTextAsync(
            Path.Combine(dir.Path, "test-script.cmd"),
            "@echo hello",
            cancellationToken
        );

        using (Environment.ExtendPath(dir.Path))
        {
            var cmd = Cli.Wrap("test-script");

            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.IsSuccess.Should().BeTrue();
            result.StandardOutput.Trim().Should().Be("hello");
        }
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_a_system_executable_using_its_file_name_and_not_run_a_copy_of_it_on_the_PATH(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "The system directories are only searched before PATH on Windows."
        );

        // Arrange
        // A program named like a system executable, in a directory that comes first on the PATH
        using var dir = TempDirectory.Create();
        var dummyDirPath = Path.GetDirectoryName(Dummy.Program.FilePath)!;
        foreach (var filePath in Directory.GetFiles(dummyDirPath))
            File.Copy(filePath, Path.Combine(dir.Path, Path.GetFileName(filePath)));

        File.Move(
            Path.Combine(dir.Path, Path.GetFileName(Dummy.Program.FilePath)),
            Path.Combine(dir.Path, "whoami.exe")
        );

        using (
            Environment.SetTempEnvironmentVariable(
                "PATH",
                dir.Path + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH")
            )
        )
        {
            var cmd = Cli.Wrap("whoami.exe")
                .WithArguments(["echo", "shadowed"])
                .WithValidation(CommandResultValidation.None);

            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            // The system whoami rejects these arguments, the copy would print them
            result.StandardOutput.Should().NotContain("shadowed");
        }
    }
}
