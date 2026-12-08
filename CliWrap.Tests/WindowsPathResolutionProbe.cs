using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CliWrap.Tests.Utils.Extensions;
using PowerKit;

namespace CliWrap.Tests;

// TEMPORARY: not a real test. It records how Windows resolves a typed file name, for comparison with CliWrap.
// ShellExecute is what Win+R uses; CreateProcess is what Process.Start does without UseShellExecute.
// Run on Windows with:
// dotnet test --project CliWrap.Tests --treenode-filter "/*/*/WindowsPathResolutionProbe/*"
// The results are in the failure message (the test always fails on purpose, so that they get printed).
[NotInParallel]
public class WindowsPathResolutionProbe
{
    // Each file reports which one ran through its exit code
    private const string Arguments = "/c exit 11";

    private sealed record Scenario(
        string Description,
        string TypedName,
        string[] CurrentDirFiles,
        string[] PathDirFiles
    );

    private static readonly Scenario[] Scenarios =
    [
        new("exe, cmd, bat in cwd", "foo", ["foo.exe", "foo.cmd", "foo.bat"], []),
        new("cmd, bat in cwd", "foo", ["foo.cmd", "foo.bat"], []),
        new("bat only in cwd", "foo", ["foo.bat"], []),
        new("cmd in cwd, exe on PATH", "foo", ["foo.cmd"], ["foo.exe"]),
        new("exe in cwd, cmd on PATH", "foo", ["foo.exe"], ["foo.cmd"]),
        new("cmd on PATH only", "foo", [], ["foo.cmd"]),
        new("dotted: exe in cwd", "foo.bar", ["foo.bar.exe"], []),
        new("dotted: cmd in cwd", "foo.bar", ["foo.bar.cmd"], []),
        new("explicit cmd, exe also exists", "foo.cmd", ["foo.cmd", "foo.exe"], []),
        new("explicit exe, cmd also exists", "foo.exe", ["foo.cmd", "foo.exe"], []),
        new("directory segment, exe", @"sub\foo", [@"sub\foo.exe"], []),
        new("directory segment, cmd", @"sub\foo", [@"sub\foo.cmd"], []),
        new("trailing dot, cmd", "foo.cmd.", ["foo.cmd"], []),
        new("trailing dot, exe", "foo.exe.", ["foo.exe"], []),
        new("trailing dot, bat", "foo.bat.", ["foo.bat"], []),
        // A file with no extension may make ShellExecute show an "open with" dialog or fail with error 1155
        // (no associated app). Close the dialog if it appears when running this locally.
        new("plain foo and foo.cmd in cwd", "foo", ["foo", "foo.cmd"], []),
        new("plain foo in cwd, foo.cmd on PATH", "foo", ["foo"], ["foo.cmd"]),
        new("plain foo on PATH, foo.cmd in cwd", "foo", ["foo.cmd"], ["foo"]),
        new("plain foo and foo.exe in cwd", "foo", ["foo", "foo.exe"], []),
    ];

    private static void CreateFiles(string dirPath, string[] fileNames)
    {
        foreach (var fileName in fileNames)
        {
            var filePath = Path.Combine(dirPath, fileName);
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);

            switch (Path.GetExtension(fileName).ToLowerInvariant())
            {
                case ".exe":
                    File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), filePath);
                    break;
                case ".cmd":
                    File.WriteAllText(filePath, "@exit /b 22");
                    break;
                case ".bat":
                    File.WriteAllText(filePath, "@exit /b 33");
                    break;
                default:
                    File.WriteAllText(filePath, "not executable");
                    break;
            }
        }
    }

    private static string Describe(int exitCode) =>
        exitCode switch
        {
            11 => "exe",
            22 => "cmd",
            33 => "bat",
            _ => $"exit {exitCode}",
        };

    private static string RunNatively(string typedName, bool useShellExecute)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = typedName,
                    Arguments = Arguments,
                    UseShellExecute = useShellExecute,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                },
            };

            process.Start();

            if (!process.WaitForExit(10_000))
            {
                process.Kill();
                return "timeout";
            }

            return Describe(process.ExitCode);
        }
        catch (Win32Exception ex)
        {
            return $"error {ex.NativeErrorCode}";
        }
        catch (Exception ex)
        {
            return ex.GetType().Name;
        }
    }

    private static async Task<string> RunWithCliWrapAsync(string typedName)
    {
        try
        {
            var result = await Cli.Wrap(typedName)
                .WithArguments(Arguments)
                .WithValidation(CommandResultValidation.None)
                .ExecuteAsync();

            return Describe(result.ExitCode);
        }
        catch (Win32Exception ex)
        {
            return $"error {ex.NativeErrorCode}";
        }
        catch (Exception ex)
        {
            return ex.GetType().Name;
        }
    }

    [Test]
    public async Task Probe()
    {
        Skip.Unless(OperatingSystem.IsWindows(), "Only meaningful on Windows.");

        var table = new StringBuilder().AppendLine();
        table.AppendLine(
            $"{"scenario", -36} {"typed", -10} {"ShellExecute (Win+R)", -22} {"CreateProcess", -15} CliWrap"
        );

        foreach (var scenario in Scenarios)
        {
            using var currentDir = TempDirectory.Create();
            using var pathDir = TempDirectory.Create();

            CreateFiles(currentDir.Path, scenario.CurrentDirFiles);
            CreateFiles(pathDir.Path, scenario.PathDirFiles);

            using (Environment.SetTempCurrentDirectory(currentDir.Path))
            using (Environment.ExtendPath(pathDir.Path))
            {
                var shellExecute = RunNatively(scenario.TypedName, true);

                var createProcess = RunNatively(scenario.TypedName, false);
                var cliWrap = await RunWithCliWrapAsync(scenario.TypedName);

                table.AppendLine(
                    $"{scenario.Description, -36} {scenario.TypedName, -10} {shellExecute, -22} {createProcess, -15} {cliWrap}"
                );
            }
        }

        throw new InvalidOperationException(table.ToString());
    }
}
