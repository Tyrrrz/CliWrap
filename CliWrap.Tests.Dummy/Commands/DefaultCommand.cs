using System.Threading.Tasks;
using CliFx;
using CliFx.Binding;
using CliFx.Infrastructure;

namespace CliWrap.Tests.Dummy.Commands;

// Explicitly define a default command that returns 0 on exit.
// CliFx's auto-generated default command does not return 0.
[Command]
public partial class DefaultCommand : ICommand
{
    public ValueTask ExecuteAsync(IConsole console) => default;
}
