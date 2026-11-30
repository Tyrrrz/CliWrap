using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CliFx;
using CliFx.Binding;
using CliFx.Infrastructure;

namespace CliWrap.Tests.Dummy.Commands;

// Starts the specified process via CliWrap and prints its ID
[Command("spawn")]
public partial class SpawnCommand : ICommand
{
    [CommandParameter(0)]
    public required string FilePath { get; set; }

    [CommandParameter(1)]
    public IReadOnlyList<string> Arguments { get; set; } = [];

    [CommandOption("wait", Description = "Wait for the spawned process to exit.")]
    public bool Wait { get; set; }

    [CommandOption(
        "no-kill-on-parent-exit",
        Description = "Don't use KillOnParentExit, to rely only on the managed shutdown handling."
    )]
    public bool NoKillOnParentExit { get; set; }

    public async ValueTask ExecuteAsync(IConsole console)
    {
        var task = Cli.Wrap(FilePath)
            .WithArguments(Arguments)
            .WithValidation(CommandResultValidation.None)
            .ExecuteAsync(startInfo =>
            {
                if (
                    NoKillOnParentExit
                    && (
                        OperatingSystem.IsWindows()
                        || OperatingSystem.IsLinux()
                        || OperatingSystem.IsAndroid()
                    )
                )
                {
                    startInfo.KillOnParentExit = false;
                }
            });

        await console.Output.WriteLineAsync(task.ProcessId.ToString());

        if (Wait)
            await task;
    }
}
