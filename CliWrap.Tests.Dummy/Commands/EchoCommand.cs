using System.Collections.Generic;
using System.Threading.Tasks;
using CliFx;
using CliFx.Binding;
using CliFx.Infrastructure;
using CliWrap.Tests.Dummy.Commands.Shared;

namespace CliWrap.Tests.Dummy.Commands;

[Command("echo")]
public partial class EchoCommand : ICommand
{
    [CommandParameter(0)]
    public required IReadOnlyList<string> Items { get; set; }

    [CommandOption("target", Converter = typeof(OutputTargetInputConverter))]
    public OutputTarget Target { get; set; } = OutputTarget.StandardOutput;

    [CommandOption("separator")]
    public string Separator { get; set; } = " ";

    public async ValueTask ExecuteAsync(IConsole console)
    {
        foreach (var writer in console.GetWriters(Target))
            await writer.WriteLineAsync(string.Join(Separator, Items));
    }
}
