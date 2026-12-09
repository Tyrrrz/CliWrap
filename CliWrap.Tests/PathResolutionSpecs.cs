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
    // Copies the dummy (or its script) into a new temporary directory (or its subdirectory), under the name "dummy"
    // (with the same extension), so that it can't be found next to the test process by accident.
    private static TempDirectory CreateTempDirectoryWithDummy(
        bool isScript,
        out string dummyFileName,
        string? subDirName = null
    )
    {
        var originalFilePath = isScript ? Dummy.Program.ScriptFilePath : Dummy.Program.FilePath;

        var dir = TempDirectory.Create();
        var targetDirPath = subDirName is not null ? Path.Combine(dir.Path, subDirName) : dir.Path;
        Directory.Copy(Path.GetDirectoryName(originalFilePath), targetDirPath);

        dummyFileName = Path.GetFileName(originalFilePath).Replace("CliWrap.Tests.Dummy", "dummy");
        File.Move(
            Path.Combine(targetDirPath, Path.GetFileName(originalFilePath)),
            Path.Combine(targetDirPath, dummyFileName)
        );

        return dir;
    }

    [Test, Timeout(15000)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_an_unqualified_target_file_name(
        bool isScript,
        bool isOnPath,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var dir = CreateTempDirectoryWithDummy(isScript, out var dummyFileName);

        var cmd = Cli.Wrap(dummyFileName).WithArguments(["echo", "Hello world!"]);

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
        using var dir = CreateTempDirectoryWithDummy(isScript, out _);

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
        using var dir = CreateTempDirectoryWithDummy(isScript, out _);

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
        using var dir = CreateTempDirectoryWithDummy(isScript, out var dummyFileName, "sub");

        var cmd = Cli.Wrap("sub/" + dummyFileName).WithArguments(["echo", "Hello world!"]);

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
        using var dir = CreateTempDirectoryWithDummy(isScript, out _, "sub");

        var cmd = Cli.Wrap("sub/dummy").WithArguments(["echo", "Hello world!"]);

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
        const string SubDirName = "100%PATH% secret R&D (boring) files";
        using var dir = CreateTempDirectoryWithDummy(isScript, out var dummyFileName, SubDirName);

        var cmd = Cli.Wrap(Path.Combine(dir.Path, SubDirName, dummyFileName))
            .WithArguments(["echo", "Hello world!"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    // Only Windows ignores the quotes and the spaces around the file path
    [RunOn(OS.Windows)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_a_target_file_path_that_is_surrounded_by_quotes_and_spaces(
        bool isScript,
        bool isFullyQualified,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var dir = CreateTempDirectoryWithDummy(isScript, out var dummyFileName);

        var targetFilePath = isFullyQualified
            ? Path.Combine(dir.Path, dummyFileName)
            : dummyFileName;

        // %PATH% is only passed through verbatim if a script is recognized as such and its arguments
        // are escaped for cmd.exe, even though the target is not a plain file path
        var cmd = Cli.Wrap($" \"{targetFilePath}\" ").WithArguments(["echo", "%PATH%"]);

        using (Environment.SetTempCurrentDirectory(dir.Path))
        {
            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("%PATH%");
        }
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
