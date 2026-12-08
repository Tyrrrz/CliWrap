using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using CliWrap.Buffered;
using CliWrap.Tests.Utils.Extensions;
using PowerKit;

namespace CliWrap.Tests;

// File.WriteAllText[Async] may leak file handles to forked processes on Linux,
// which can interfere with other tests if run in parallel.
[NotInParallel]
public class ArgumentEscapingSpecs
{
    // Windows scripts can't easily emit line breaks, so it forwards to the dummy program with this separator
    private const string WindowsScriptLineSeparator = "#!#!#";

    [Test, Timeout(15000)]
    // The space before --foo is needed to avoid treating that argument as an option
    // https://github.com/Tyrrrz/CliFx/issues/202
    [Arguments([" --foo", "bar baz"])]
    [Arguments(["foo \"bar\" baz", "\"quoted\""])]
    [Arguments(["foo\\bar", "C:\\Program Files\\", "trailing\\"])]
    [Arguments(["$HOME", "a && b", "x;y|z"])]
    [Arguments(["%PATH%", "!PATH!", "100%", "caret^"])]
    [Arguments(["*", "?", "a=b", "x,y"])]
    public async Task I_can_execute_a_command_on_an_executable_with_the_arguments_passed_through_verbatim(
        string[] arguments,
        CancellationToken cancellationToken
    )
    {
        // Arrange
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(a =>
                a.Add("echo").Add(arguments).Add("--separator").Add(Environment.NewLine)
            );

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Should().ConsistOfLines(arguments);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_an_executable_with_formattable_arguments_passed_using_invariant_culture(
        CancellationToken cancellationToken
    )
    {
        // Arrange

        // CurrentCulture is async-local, so this doesn't leak into other tests
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");

        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments(a =>
                a.Add("echo")
                    .Add(3.14)
                    .Add(-5)
                    .Add(89.13)
                    .Add("--separator")
                    .Add(Environment.NewLine)
            );

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result.StandardOutput.Should().ConsistOfLines(["3.14", "-5", "89.13"]);
    }

    [Test, Timeout(15000)]
    // The space before --foo is needed to avoid treating that argument as an option on Windows,
    // where the script forwards its arguments to the dummy program
    // https://github.com/Tyrrrz/CliFx/issues/202
    [Arguments([" --foo", "bar baz"])]
    [Arguments(["foo \"bar\" baz", "\"quoted\""])]
    [Arguments(["foo\\bar", "C:\\Program Files\\", "trailing\\"])]
    [Arguments(["$HOME", "a && b", "x;y|z"])]
    [Arguments(["%PATH%", "!PATH!", "100%", "caret^"])]
    [Arguments(["*", "?", "a=b", "x,y"])]
    public async Task I_can_execute_a_command_on_a_script_with_the_arguments_passed_through_verbatim(
        string[] arguments,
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
                ? $"""
                @"{Dummy.Program.FilePath}" echo %* --separator {WindowsScriptLineSeparator}
                """
                : """
                #!/bin/sh
                for arg in "$@"; do
                  printf '%s\n' "$arg"
                done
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

        var cmd = Cli.Wrap(targetFilePath).WithArguments(arguments);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result
            .StandardOutput.Replace(WindowsScriptLineSeparator, Environment.NewLine)
            .Should()
            .ConsistOfLines(arguments);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_a_script_located_in_a_directory_with_special_characters_in_its_name(
        CancellationToken cancellationToken
    )
    {
        // Arrange
        using var dir = TempDirectory.Create();

        // On Windows, the script path is parsed by cmd.exe, which treats these characters specially
        var scriptDirPath = Path.Combine(dir.Path, "R&D (x) ^caret %PATH% 100%");
        Directory.CreateDirectory(scriptDirPath);

        var targetFilePath = Path.Combine(
            scriptDirPath,
            OperatingSystem.IsWindows() ? "test-script.cmd" : "test-script.sh"
        );

        await File.WriteAllTextAsync(
            targetFilePath,
            OperatingSystem.IsWindows()
                ? $"""
                @"{Dummy.Program.FilePath}" echo %* --separator {WindowsScriptLineSeparator}
                """
                : """
                #!/bin/sh
                for arg in "$@"; do
                  printf '%s\n' "$arg"
                done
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

        var cmd = Cli.Wrap(targetFilePath).WithArguments(["foo", "bar"]);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result
            .StandardOutput.Replace(WindowsScriptLineSeparator, Environment.NewLine)
            .Should()
            .ConsistOfLines(["foo", "bar"]);
    }

    [Test, Timeout(15000)]
    public async Task I_can_execute_a_command_on_a_script_with_trailing_dots_in_its_file_path_and_the_arguments_are_passed_through_verbatim(
        CancellationToken cancellationToken
    )
    {
        Skip.Unless(
            OperatingSystem.IsWindows(),
            "Windows ignores trailing dots in file names, which only matters for scripts run by cmd.exe."
        );

        // Arrange
        string[] arguments = ["a & echo INJECTED", "%PATH%"];

        // Windows scripts can't easily emit line breaks, so it forwards to the dummy program with this separator
        const string WindowsScriptLineSeparator = "#!#!#";

        using var dir = TempDirectory.Create();

        var scriptFilePath = Path.Combine(dir.Path, "test-script.cmd");

        await File.WriteAllTextAsync(
            scriptFilePath,
            $"""
            @"{Dummy.Program.FilePath}" echo %* --separator {WindowsScriptLineSeparator}
            """,
            cancellationToken
        );

        // Windows still runs test-script.cmd, but a naive extension check wouldn't see it as a script
        var cmd = Cli.Wrap(scriptFilePath + ". ").WithArguments(arguments);

        // Act
        var result = await cmd.ExecuteBufferedAsync(cancellationToken);

        // Assert
        result
            .StandardOutput.Replace(WindowsScriptLineSeparator, Environment.NewLine)
            .Should()
            .ConsistOfLines(arguments);
    }
}
