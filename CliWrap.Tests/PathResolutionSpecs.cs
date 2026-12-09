using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap.Buffered;
using CliWrap.Tests.Utils.Extensions;
using PowerKit;
using PowerKit.Extensions;
using TUnit.Core.Enums;

namespace CliWrap.Tests;

// Modifies process-level global state: working directory and environment variables
[NotInParallel]
public class PathResolutionSpecs
{
    [Test, Timeout(15000)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_an_unqualified_target_file_name(
        bool isScript,
        bool isOnPath,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var originalFilePath = isScript ? Dummy.Program.ScriptFilePath : Dummy.Program.FilePath;

        using var dir = TempDirectory.Create();
        Directory.Copy(Path.GetDirectoryName(originalFilePath), dir.Path);

        // Renamed so that it can't be found next to the test process
        var fileName = Path.GetFileName(originalFilePath).Replace("CliWrap.Tests.Dummy", "dummy");
        File.Move(
            Path.Combine(dir.Path, Path.GetFileName(originalFilePath)),
            Path.Combine(dir.Path, fileName)
        );

        var cmd = Cli.Wrap(fileName).WithArguments(["echo", "Hello world!"]);

        using (
            isOnPath
                ? Environment.ExtendPath(dir.Path)
                : Environment.SetTempCurrentDirectory(dir.Path)
        )
        {
            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("Hello world!");
        }
    }

    [Test, Timeout(15000)]
    // Extension-less resolution is only relevant to Windows
    [RunOn(OS.Windows)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_an_unqualified_target_file_name_without_extension(
        bool isScript,
        bool isOnPath,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var originalFilePath = isScript ? Dummy.Program.ScriptFilePath : Dummy.Program.FilePath;

        using var dir = TempDirectory.Create();
        Directory.Copy(Path.GetDirectoryName(originalFilePath), dir.Path);

        // Renamed so that it can't be found next to the test process
        File.Move(
            Path.Combine(dir.Path, Path.GetFileName(originalFilePath)),
            Path.Combine(
                dir.Path,
                Path.GetFileName(originalFilePath).Replace("CliWrap.Tests.Dummy", "dummy")
            )
        );

        var cmd = Cli.Wrap("dummy").WithArguments(["echo", "Hello world!"]);

        using (
            isOnPath
                ? Environment.ExtendPath(dir.Path)
                : Environment.SetTempCurrentDirectory(dir.Path)
        )
        {
            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("Hello world!");
        }
    }

    [Test, Timeout(15000)]
    // Extension-less resolution is only relevant to Windows
    [RunOn(OS.Windows)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_an_unqualified_target_file_name_without_extension_even_if_a_file_without_extension_also_exists(
        bool isScript,
        CancellationToken cancellationToken
    )
    {
        // Arrange (this is how NPM ships its CLI: a shell script, next to a CMD script with the same name)
        var originalFilePath = isScript ? Dummy.Program.ScriptFilePath : Dummy.Program.FilePath;

        using var dir = TempDirectory.Create();
        Directory.Copy(Path.GetDirectoryName(originalFilePath), dir.Path);

        // Renamed so that it can't be found next to the test process
        File.Move(
            Path.Combine(dir.Path, Path.GetFileName(originalFilePath)),
            Path.Combine(
                dir.Path,
                Path.GetFileName(originalFilePath).Replace("CliWrap.Tests.Dummy", "dummy")
            )
        );

        await File.WriteAllTextAsync(
            Path.Combine(dir.Path, "dummy"),
            "not executable",
            cancellationToken
        );

        var cmd = Cli.Wrap("dummy").WithArguments(["echo", "Hello world!"]);

        using (Environment.SetTempCurrentDirectory(dir.Path))
        {
            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("Hello world!");
        }
    }

    [Test, Timeout(15000)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_a_relative_target_file_path(
        bool isScript,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var originalFilePath = isScript ? Dummy.Program.ScriptFilePath : Dummy.Program.FilePath;

        using var dir = TempDirectory.Create();
        Directory.Copy(Path.GetDirectoryName(originalFilePath), Path.Combine(dir.Path, "sub"));

        var cmd = Cli.Wrap("sub/" + Path.GetFileName(originalFilePath))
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
    // Extension-less resolution is only relevant to Windows
    [RunOn(OS.Windows)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_a_relative_target_file_path_without_extension(
        bool isScript,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var originalFilePath = isScript ? Dummy.Program.ScriptFilePath : Dummy.Program.FilePath;

        using var dir = TempDirectory.Create();
        Directory.Copy(Path.GetDirectoryName(originalFilePath), Path.Combine(dir.Path, "sub"));

        var cmd = Cli.Wrap("sub/" + Path.GetFileNameWithoutExtension(originalFilePath))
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
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_a_target_file_path_that_contains_special_characters(
        bool isScript,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var originalFilePath = isScript ? Dummy.Program.ScriptFilePath : Dummy.Program.FilePath;

        using var dir = TempDirectory.Create();

        var targetDirPath = Path.Combine(dir.Path, "100%PATH% secret R&D (boring) files");
        Directory.Copy(Path.GetDirectoryName(originalFilePath), targetDirPath);

        var cmd = Cli.Wrap(Path.Combine(targetDirPath, Path.GetFileName(originalFilePath)))
            .WithArguments(["echo", "Hello world!"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test]
    [Arguments("I_do_not_exist")]
    [Arguments("I_do_not_exist.exe")]
    [Arguments("sub/I_do_not_exist")]
    public void I_can_try_to_execute_a_command_and_get_an_error_if_the_target_file_path_does_not_exist(
        string targetFilePath
    )
    {
        // Arrange
        var cmd = Cli.Wrap(targetFilePath);

        // Act
        var act = () => cmd.ExecuteAsync();

        // Assert

        // Should throw synchronously
        // https://github.com/Tyrrrz/CliWrap/issues/139
        act.Should().Throw<Win32Exception>();
    }
}
