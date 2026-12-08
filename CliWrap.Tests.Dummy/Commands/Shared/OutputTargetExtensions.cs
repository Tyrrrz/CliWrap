using System.Collections.Generic;
using CliFx.Infrastructure;

namespace CliWrap.Tests.Dummy.Commands.Shared;

internal static class OutputTargetExtensions
{
    extension(IConsole console)
    {
        public IEnumerable<ConsoleWriter> GetWriters(OutputTarget target)
        {
            if (target.HasFlag(OutputTarget.StandardOutput))
                yield return console.Output;

            if (target.HasFlag(OutputTarget.StandardError))
                yield return console.Error;
        }
    }
}
