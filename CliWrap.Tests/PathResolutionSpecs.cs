using System;
using System.Collections.Generic;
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
    // Copies the dummy into a new temporary directory (or its subdirectory), under the name "dummy"
    // (with the same extension), so that it can't be found next to the test process by accident.
    // Optionally, also makes the temporary directory the working directory and/or adds it to the PATH.
    // Disposing the result reverts all of that and deletes the directory.
    private static IDisposable CreateTempDirectoryWithDummy(
        Dummy.EntryKind kind,
        out string dirPath,
        out string dummyFileName,
        string? subDirName = null,
        bool isOnPath = false,
        bool isWorkingDirectory = false
    )
    {
        var originalFilePath = Dummy.Program.GetFilePath(kind);

        var dir = TempDirectory.Create();
        dirPath = dir.Path;

        var dummyDirPath = subDirName is not null ? Path.Combine(dirPath, subDirName) : dirPath;
        Directory.Copy(Path.GetDirectoryName(originalFilePath), dummyDirPath);

        dummyFileName = Path.GetFileName(originalFilePath).Replace("CliWrap.Tests.Dummy", "dummy");

        File.Move(
            Path.Combine(dummyDirPath, Path.GetFileName(originalFilePath)),
            Path.Combine(dummyDirPath, dummyFileName)
        );

        // Disposed in order: the working directory must be reverted before the directory is deleted
        var disposables = new List<IDisposable>();

        if (isOnPath)
            disposables.Add(Environment.ExtendPath(dirPath));

        if (isWorkingDirectory)
            disposables.Add(Environment.SetTempCurrentDirectory(dirPath));

        disposables.Add(dir);

        return Disposable.Merge(disposables);
    }

    [Test, Timeout(15000)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_an_unqualified_target_file_name(
        Dummy.EntryKind kind,
        bool isOnPath,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var scope = CreateTempDirectoryWithDummy(
            kind,
            out _,
            out var dummyFileName,
            isOnPath: isOnPath,
            isWorkingDirectory: !isOnPath
        );

        var cmd = Cli.Wrap(dummyFileName).WithArguments(["echo", "Hello world!"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    // Extension-less resolution is only relevant to Windows
    [RunOn(OS.Windows)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_an_unqualified_target_file_name_without_extension(
        Dummy.EntryKind kind,
        bool isOnPath,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var scope = CreateTempDirectoryWithDummy(
            kind,
            out _,
            out _,
            isOnPath: isOnPath,
            isWorkingDirectory: !isOnPath
        );

        var cmd = Cli.Wrap("dummy").WithArguments(["echo", "Hello world!"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    // Extension-less resolution is only relevant to Windows
    [RunOn(OS.Windows)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_an_unqualified_target_file_name_without_extension_even_if_a_non_executable_file_with_the_same_name_also_exists(
        Dummy.EntryKind kind,
        CancellationToken cancellationToken
    )
    {
        // This tests a scenario where, for example both foo and foo.exe exist in the same directory,
        // and the user executes "foo", which should prioritize the executable file over the non-executable one.
        // In the real world, this exact scenario is observed with NPM, which ships npm.cmd for Windows and
        // npm (shell script) for other systems, both in the same installation/package.

        // Arrange
        using var scope = CreateTempDirectoryWithDummy(
            kind,
            out var dirPath,
            out _,
            isWorkingDirectory: true
        );

        await File.WriteAllTextAsync(
            Path.Combine(dirPath, "dummy"),
            "not executable",
            cancellationToken
        );

        var cmd = Cli.Wrap("dummy").WithArguments(["echo", "Hello world!"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_a_relative_target_file_path(
        Dummy.EntryKind kind,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var scope = CreateTempDirectoryWithDummy(
            kind,
            out _,
            out var dummyFileName,
            "sub",
            isWorkingDirectory: true
        );

        var cmd = Cli.Wrap("sub/" + dummyFileName).WithArguments(["echo", "Hello world!"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    // Extension-less resolution is only relevant to Windows
    [RunOn(OS.Windows)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_a_relative_target_file_path_without_extension(
        Dummy.EntryKind kind,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var scope = CreateTempDirectoryWithDummy(
            kind,
            out _,
            out _,
            "sub",
            isWorkingDirectory: true
        );

        var cmd = Cli.Wrap("sub/dummy").WithArguments(["echo", "Hello world!"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("Hello world!");
    }

    [Test, Timeout(15000)]
    [MatrixDataSource]
    public async Task I_can_execute_a_command_using_a_target_file_path_that_contains_special_characters(
        Dummy.EntryKind kind,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        const string SubDirName = "100%PATH% secret R&D (boring) files";

        using var scope = CreateTempDirectoryWithDummy(
            kind,
            out var dirPath,
            out var dummyFileName,
            SubDirName
        );

        var cmd = Cli.Wrap(Path.Combine(dirPath, SubDirName, dummyFileName))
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
