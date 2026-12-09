using System;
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

        // A name with a dot is taken to have an extension ("foo.bar" doesn't run foo.bar.exe), so the
        // original name (CliWrap.Tests.Dummy) can't be used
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
}
