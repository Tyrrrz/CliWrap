using System;

namespace CliWrap.Tests.Dummy.Commands.Shared;

[Flags]
public enum OutputTarget
{
    StandardOutput = 1,
    StandardError = 2,
    Both = StandardOutput | StandardError,
}
