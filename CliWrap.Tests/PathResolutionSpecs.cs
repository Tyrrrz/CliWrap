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

// Modifying current process's state: working directory and environment variables
[NotInParallel]
public class PathResolutionSpecs
{
    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_an_executable_located_in_the_working_directory_by_its_unqualified_file_name(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var dir = TempDirectory.Create();
        Directory.Copy(Path.GetDirectoryName(Dummy.Program.FilePath), dir.Path);

        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["echo", "Hello world!"]);

        using (Environment.SetTempCurrentDirectory(dir.Path))
        {
            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("Hello world!");
        }
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_an_executable_located_in_the_working_directory_by_its_unqualified_file_name_without_extension(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Extension-less resolution for executables is only relevant to Windows."
        );

        // Arrange
        using var dir = TempDirectory.Create();
        Directory.Copy(Path.GetDirectoryName(Dummy.Program.FilePath), dir.Path);

        var cmd = Cli.Wrap(Path.GetFileNameWithoutExtension(Dummy.Program.FilePath))
            .WithArguments(["echo", "Hello world!"]);

        using (Environment.SetTempCurrentDirectory(dir.Path))
        {
            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("Hello world!");
        }
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_a_script_located_in_the_working_directory_by_its_unqualified_file_name(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Extension-less resolution for scripts is only relevant to Windows."
        );

        // Arrange
        using var dir = TempDirectory.Create();
        await File.WriteAllTextAsync(
            Path.Combine(dir.Path, "test-script.cmd"),
            "@echo Hello world!",
            cancellationToken
        );

        var cmd = Cli.Wrap("test-script");

        using (Environment.SetTempCurrentDirectory(dir.Path))
        {
            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("Hello world!");
        }
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_an_executable_located_on_the_PATH_by_its_unqualified_file_name(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var dir = TempDirectory.Create();
        Directory.Copy(Path.GetDirectoryName(Dummy.Program.FilePath), dir.Path);

        var cmd = Cli.Wrap(Dummy.Program.FilePath).WithArguments(["echo", "Hello world!"]);

        using (Environment.ExtendPath(dir.Path))
        {
            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("Hello world!");
        }
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_an_executable_located_on_the_PATH_by_its_unqualified_file_name_without_extension(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Extension-less resolution for executables is only relevant to Windows."
        );

        // Arrange
        using var dir = TempDirectory.Create();
        Directory.Copy(Path.GetDirectoryName(Dummy.Program.FilePath), dir.Path);

        var cmd = Cli.Wrap(Path.GetFileNameWithoutExtension(Dummy.Program.FilePath))
            .WithArguments(["echo", "Hello world!"]);

        using (Environment.ExtendPath(dir.Path))
        {
            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("Hello world!");
        }
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_a_script_located_on_the_PATH_by_its_unqualified_file_name_without_extension(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Extension-less resolution for scripts is only relevant to Windows."
        );

        // Arrange
        using var dir = TempDirectory.Create();
        await File.WriteAllTextAsync(
            Path.Combine(dir.Path, "test-script.cmd"),
            "@echo Hello world!",
            cancellationToken
        );

        var cmd = Cli.Wrap("test-script");

        using (Environment.ExtendPath(dir.Path))
        {
            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("Hello world!");
        }
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_an_executable_located_in_the_system_directory_by_its_unqualified_file_name(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "System directory is a concept that is only relevant to Windows."
        );

        // Arrange
        using var dir = TempDirectory.Create();
        Directory.Copy(Path.GetDirectoryName(Dummy.Program.FilePath), dir.Path);
        File.Move(
            Path.Combine(dir.Path, Path.GetFileName(Dummy.Program.FilePath)),
            Path.Combine(dir.Path, "whoami.exe")
        );

        using (Environment.ExtendPath(dir.Path, true))
        {
            var cmd = Cli.Wrap("whoami.exe")
                .WithArguments(["echo", "Hello world!"])
                .WithValidation(CommandResultValidation.None);

            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Should().NotContain("Hello world!");
        }
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_an_executable_located_in_the_system_directory_by_its_unqualified_file_name_without_extension(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "System directory is a concept that is only relevant to Windows."
        );

        // Arrange
        using var dir = TempDirectory.Create();
        Directory.Copy(Path.GetDirectoryName(Dummy.Program.FilePath), dir.Path);
        File.Move(
            Path.Combine(dir.Path, Path.GetFileName(Dummy.Program.FilePath)),
            Path.Combine(dir.Path, "whoami.exe")
        );

        using (Environment.ExtendPath(dir.Path, true))
        {
            var cmd = Cli.Wrap("whoami")
                .WithArguments(["echo", "Hello world!"])
                .WithValidation(CommandResultValidation.None);

            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Should().NotContain("Hello world!");
        }
    }
}
