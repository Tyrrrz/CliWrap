using System;
using CliFx.Activation;

namespace CliWrap.Tests.Dummy.Commands.Shared;

internal class OutputTargetInputConverter : ScalarInputConverter<OutputTarget>
{
    public override OutputTarget Convert(string? rawValue)
    {
        if (string.Equals(rawValue, "stdout", StringComparison.OrdinalIgnoreCase))
            return OutputTarget.StandardOutput;
        if (string.Equals(rawValue, "stderr", StringComparison.OrdinalIgnoreCase))
            return OutputTarget.StandardError;

        return Enum.Parse<OutputTarget>(rawValue, true);
    }
}
