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
public class ScriptEscapingSpecs
{
    // A script that forwards its arguments to another program, like npm.cmd or gradlew.bat do
    private static async Task<string> CreateForwardingScriptAsync(
        string dirPath,
        string fileName,
        CancellationToken cancellationToken
    )
    {
        var filePath = Path.Combine(dirPath, fileName);

        await File.WriteAllTextAsync(
            filePath,
            $"""
            @"{Dummy.Program.FilePath}" echo %* --separator ###
            """,
            cancellationToken
        );

        return filePath;
    }

    [Test, Timeout(15000)]
    [Arguments("forward.cmd")]
    [Arguments("forward.bat")]
    public async Task I_can_execute_a_command_on_a_script_and_have_its_arguments_passed_verbatim(
        string fileName,
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Script files are only run by cmd.exe on Windows."
        );

        // Arrange
        // Arguments that cmd.exe would otherwise read as operators, variables or escapes
        string[] arguments =
        [
            "a&b",
            "a & echo INJECTED",
            "x|y",
            "<in>",
            "q\"uote",
            "\"quoted\"",
            "%PATH%",
            "100%",
            "caret^",
            "bang!",
            "!PATH!",
            "two words",
            "(paren)",
            "semi;colon",
            "a=b",
            "comma,separated",
            @"trailing\",
            @"C:\dir with space\",
            @"back\\slash",
            "back\\\"slash",
            "back\\\\\"slash",
        ];

        using var dir = TempDirectory.Create();
        var filePath = await CreateForwardingScriptAsync(dir.Path, fileName, cancellationToken);

        var cmd = Cli.Wrap(filePath).WithArguments(arguments);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be(string.Join("###", arguments));
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_a_script_located_in_a_directory_with_special_characters_in_its_name(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Script files are only run by cmd.exe on Windows."
        );

        // Arrange
        using var dir = TempDirectory.Create();

        // Characters that cmd.exe would otherwise read as operators or variables
        var subDirPath = Path.Combine(dir.Path, "R&D (x) ^caret %PATH% 100%");
        Directory.CreateDirectory(subDirPath);

        var filePath = await CreateForwardingScriptAsync(
            subDirPath,
            "forward.cmd",
            cancellationToken
        );

        var cmd = Cli.Wrap(filePath).WithArguments(["a & echo INJECTED", "%PATH%"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("a & echo INJECTED###%PATH%");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_a_script_using_its_short_name_and_have_its_arguments_passed_verbatim(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Script files are only run by cmd.exe on Windows."
        );

        // Arrange
        using var dir = TempDirectory.Create();
        await CreateForwardingScriptAsync(dir.Path, "forward-short.cmd", cancellationToken);

        using (Environment.ExtendPath(dir.Path))
        {
            var cmd = Cli.Wrap("forward-short").WithArguments(["a & echo INJECTED", "%PATH%"]);

            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("a & echo INJECTED###%PATH%");
        }
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_a_script_and_have_an_argument_with_non_breaking_spaces_passed_as_a_single_argument(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Script files are only run by cmd.exe on Windows."
        );

        // Arrange
        using var dir = TempDirectory.Create();
        var filePath = await CreateForwardingScriptAsync(
            dir.Path,
            "forward.cmd",
            cancellationToken
        );

        // A raw argument string, so it is split again before being escaped for cmd.exe.
        // Only space and tab separate arguments, so this is one argument. The script's output
        // is decoded with the console code page, so only the separators are checked here.
        var cmd = Cli.Wrap(filePath).WithArguments("alpha\u00A0beta\u2003gamma");

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        var output = result.StandardOutput.Trim();
        output.Should().StartWith("alpha").And.EndWith("gamma").And.NotContain("###");
    }

    [Test, Timeout(15000)]
    [Arguments(".")]
    [Arguments(" ")]
    [Arguments(". .")]
    public async Task I_can_execute_a_command_on_a_script_whose_path_has_trailing_dots_or_spaces_and_have_its_arguments_passed_verbatim(
        string suffix,
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Script files are only run by cmd.exe on Windows."
        );

        // Arrange
        using var dir = TempDirectory.Create();
        var filePath = await CreateForwardingScriptAsync(
            dir.Path,
            "forward.cmd",
            cancellationToken
        );

        // Windows ignores the trailing dots and spaces, so this still runs forward.cmd
        var cmd = Cli.Wrap(filePath + suffix).WithArguments(["a & echo INJECTED", "%PATH%"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("a & echo INJECTED###%PATH%");
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_a_script_using_a_relative_path_and_a_different_working_directory(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Script files are only run by cmd.exe on Windows."
        );

        // Arrange
        // The script has to be under the current directory to have a relative path to it
        var dirName = $"Scripts-{Guid.NewGuid():N}";
        var dirPath = Path.Combine(Directory.GetCurrentDirectory(), dirName);
        Directory.CreateDirectory(dirPath);

        try
        {
            await CreateForwardingScriptAsync(dirPath, "forward-relative.cmd", cancellationToken);

            using var workingDir = TempDirectory.Create();

            // The relative path is resolved against the current directory of this process,
            // not against the working directory of the command
            var cmd = Cli.Wrap(Path.Combine(dirName, "forward-relative.cmd"))
                .WithWorkingDirectory(workingDir.Path)
                .WithArguments(["a & echo INJECTED"]);

            // Act
            var result = await cmd.ExecuteBufferedAsync(cancellationToken);

            // Assert
            result.StandardOutput.Trim().Should().Be("a & echo INJECTED");
        }
        finally
        {
            Directory.Delete(dirPath, true);
        }
    }

    [Test, Timeout(15000)]
    [Arguments("\"{0}\"")]
    [Arguments(" \"{0}\" ")]
    [Arguments(" {0} ")]
    public async Task I_can_execute_a_command_on_a_script_whose_path_is_quoted_or_padded_and_have_its_arguments_passed_verbatim(
        string format,
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Script files are only run by cmd.exe on Windows."
        );

        // Arrange
        using var dir = TempDirectory.Create();
        var filePath = await CreateForwardingScriptAsync(
            dir.Path,
            "forward.cmd",
            cancellationToken
        );

        // System.Diagnostics.Process trims the path and starts the file inside the quotes
        var cmd = Cli.Wrap(string.Format(format, filePath))
            .WithArguments(["a & echo INJECTED", "%PATH%"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Trim().Should().Be("a & echo INJECTED###%PATH%");
    }
}
