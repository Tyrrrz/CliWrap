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

// Modifies process-level global state: working directory and environment variables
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

        // A name with a dot is taken to have an extension ("foo.bar" doesn't run foo.bar.exe), so the
        // dummy executable (CliWrap.Tests.Dummy) needs to be renamed.
        File.Move(
            Path.Combine(dir.Path, Path.GetFileName(Dummy.Program.FilePath)),
            Path.Combine(dir.Path, "test-executable.exe")
        );

        var cmd = Cli.Wrap("test-executable").WithArguments(["echo", "Hello world!"]);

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

        using var dir = TempDirectory.Create();

        var targetFilePath = Path.Combine(
            dir.Path,
            OperatingSystem.IsWindows() ? "test-script.cmd" : "test-script.sh"
        );

        await File.WriteAllTextAsync(
            targetFilePath,
            OperatingSystem.IsWindows()
                ? """
                @echo Hello world!
                """
                : """
                #!/bin/sh
                echo Hello world!
                """,
            cancellationToken
        );

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                targetFilePath,
                File.GetUnixFileMode(targetFilePath) | UnixFileMode.UserExecute
            );
        }

        var cmd = Cli.Wrap(Path.GetFileName(targetFilePath));

        using (Environment.SetTempCurrentDirectory(dir.Path))
        {
            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("Hello world!");
        }
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_a_script_located_in_the_working_directory_by_its_unqualified_file_name_without_extension(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Extension-less resolution for scripts is only relevant to Windows."
        );

        using var dir = TempDirectory.Create();

        var targetFilePath = Path.Combine(
            dir.Path,
            OperatingSystem.IsWindows() ? "test-script.cmd" : "test-script.sh"
        );

        await File.WriteAllTextAsync(
            targetFilePath,
            OperatingSystem.IsWindows()
                ? """
                @echo Hello world!
                """
                : """
                #!/bin/sh
                echo Hello world!
                """,
            cancellationToken
        );

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                targetFilePath,
                File.GetUnixFileMode(targetFilePath) | UnixFileMode.UserExecute
            );
        }

        var cmd = Cli.Wrap(Path.GetFileNameWithoutExtension(targetFilePath));

        using (Environment.SetTempCurrentDirectory(dir.Path))
        {
            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("Hello world!");
        }
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_a_script_located_in_the_working_directory_by_its_unqualified_file_name_without_extension_but_with_trailing_dots(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Trailing dots in file names are only ignored on Windows."
        );

        using var dir = TempDirectory.Create();

        var targetFilePath = Path.Combine(
            dir.Path,
            OperatingSystem.IsWindows() ? "test-script.cmd" : "test-script.sh"
        );

        await File.WriteAllTextAsync(
            targetFilePath,
            OperatingSystem.IsWindows()
                ? """
                @echo Hello world!
                """
                : """
                #!/bin/sh
                echo Hello world!
                """,
            cancellationToken
        );

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                targetFilePath,
                File.GetUnixFileMode(targetFilePath) | UnixFileMode.UserExecute
            );
        }

        var cmd = Cli.Wrap(Path.GetFileName(targetFilePath) + "...");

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

        // A name with a dot is taken to have an extension ("foo.bar" doesn't run foo.bar.exe), so the
        // dummy executable (CliWrap.Tests.Dummy) needs to be renamed.
        File.Move(
            Path.Combine(dir.Path, Path.GetFileName(Dummy.Program.FilePath)),
            Path.Combine(dir.Path, "test-executable.exe")
        );

        var cmd = Cli.Wrap("test-executable").WithArguments(["echo", "Hello world!"]);

        using (Environment.ExtendPath(dir.Path))
        {
            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("Hello world!");
        }
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_a_script_located_on_the_PATH_by_its_unqualified_file_name(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var dir = TempDirectory.Create();

        var targetFilePath = Path.Combine(
            dir.Path,
            OperatingSystem.IsWindows() ? "test-script.cmd" : "test-script.sh"
        );

        await File.WriteAllTextAsync(
            targetFilePath,
            OperatingSystem.IsWindows()
                ? """
                @echo Hello world!
                """
                : """
                #!/bin/sh
                echo Hello world!
                """,
            cancellationToken
        );

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                targetFilePath,
                File.GetUnixFileMode(targetFilePath) | UnixFileMode.UserExecute
            );
        }

        var cmd = Cli.Wrap(Path.GetFileName(targetFilePath));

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

        var targetFilePath = Path.Combine(
            dir.Path,
            OperatingSystem.IsWindows() ? "test-script.cmd" : "test-script.sh"
        );

        await File.WriteAllTextAsync(
            targetFilePath,
            OperatingSystem.IsWindows()
                ? """
                @echo Hello world!
                """
                : """
                #!/bin/sh
                echo Hello world!
                """,
            cancellationToken
        );

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                targetFilePath,
                File.GetUnixFileMode(targetFilePath) | UnixFileMode.UserExecute
            );
        }

        var cmd = Cli.Wrap(Path.GetFileNameWithoutExtension(targetFilePath));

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

        // Rename the dummy executable to one of the built-in system utilities
        // and put it on the PATH, to make sure the system directory still has priority.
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

        // Rename the dummy executable to one of the built-in system utilities
        // and put it on the PATH, to make sure the system directory still has priority.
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
