using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using CliWrap.Buffered;
using CliWrap.Tests.Utils;
using Xunit;

namespace CliWrap.Tests;

public class CancellationSpecs
{
    [Fact(Timeout = 15000)]
    public async Task I_can_execute_a_command_and_it_gets_killed_when_the_current_process_exits()
    {
        // Arrange
        // The dummy spawns a child process, prints its ID, and exits without waiting for it.
        // KillOnParentExit is disabled to verify the managed shutdown handling on its own.
        var cmd = Cli.Wrap(Dummy.Program.FilePath)
            .WithArguments([
                "spawn",
                Dummy.Program.FilePath,
                "sleep",
                "00:00:20",
                "--no-kill-on-parent-exit",
            ]);

        // Act
        var result = await cmd.ExecuteBufferedAsync();

        // Assert
        var childProcessId = int.Parse(result.StandardOutput.Trim(), CultureInfo.InvariantCulture);
        await WaitForExitAsync(childProcessId);
    }

    [SkippableFact(Timeout = 15000)]
    public async Task I_can_execute_a_command_and_it_gets_killed_when_the_current_process_receives_SIGTERM()
    {
        Skip.If(OperatingSystem.IsWindows(), "SIGTERM is only supported on Unix-like systems.");

        // Arrange
        var childProcessIdTcs = new TaskCompletionSource<int>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        // The dummy spawns a child process, prints its ID, and waits for it,
        // so that it's still running when the signal arrives.
        // KillOnParentExit is disabled to verify the managed shutdown handling on its own.
        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments([
                    "spawn",
                    Dummy.Program.FilePath,
                    "sleep",
                    "00:00:20",
                    "--wait",
                    "--no-kill-on-parent-exit",
                ])
                .WithValidation(CommandResultValidation.None)
            | PipeTarget.ToDelegate(line =>
                childProcessIdTcs.TrySetResult(int.Parse(line, CultureInfo.InvariantCulture))
            );

        var task = cmd.ExecuteAsync();
        var childProcessId = await childProcessIdTcs.Task;

        // Act
        await Cli.Wrap("kill")
            .WithArguments(["-TERM", task.ProcessId.ToString(CultureInfo.InvariantCulture)])
            .ExecuteAsync();

        await task;

        // Assert
        await WaitForExitAsync(childProcessId);
    }

    [SkippableFact(Timeout = 15000)]
    public async Task I_can_execute_a_command_and_it_gets_killed_when_the_current_process_is_killed_forcefully()
    {
        Skip.IfNot(
            OperatingSystem.IsWindows() || OperatingSystem.IsLinux(),
            "KillOnParentExit is only supported on Windows and Linux."
        );

        // Arrange
        var childProcessIdTcs = new TaskCompletionSource<int>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        // The dummy spawns a child process, prints its ID, and waits for it.
        // Managed shutdown handling can't run when the process is killed, so only KillOnParentExit can help here.
        var cmd =
            Cli.Wrap(Dummy.Program.FilePath)
                .WithArguments(["spawn", Dummy.Program.FilePath, "sleep", "00:00:20", "--wait"])
                .WithValidation(CommandResultValidation.None)
            | PipeTarget.ToDelegate(line =>
                childProcessIdTcs.TrySetResult(int.Parse(line, CultureInfo.InvariantCulture))
            );

        var task = cmd.ExecuteAsync();
        var childProcessId = await childProcessIdTcs.Task;

        // Act
        using (var parentProcess = Process.GetProcessById(task.ProcessId))
            parentProcess.Kill();

        await task;

        // Assert
        await WaitForExitAsync(childProcessId);
    }

    // The kill signal is sent before the parent exits, but the OS may need a moment to tear the process down
    private static async Task WaitForExitAsync(int processId)
    {
        Process process;
        try
        {
            process = Process.GetProcessById(processId);
        }
        catch (ArgumentException)
        {
            // The process has already exited
            return;
        }

        using (process)
        {
            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await process.WaitForExitAsync(timeoutCts.Token);
        }
    }
}
