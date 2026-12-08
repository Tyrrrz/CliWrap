using System.IO;
using System.Threading.Tasks;
using CliFx;
using CliFx.Binding;
using CliFx.Infrastructure;

namespace CliWrap.Tests.Dummy.Commands;

[Command("pwd")]
public partial class PrintWorkingDirectoryCommand : ICommand
{
    public async ValueTask ExecuteAsync(IConsole console) =>
        await console.Output.WriteLineAsync(Directory.GetCurrentDirectory());
}
