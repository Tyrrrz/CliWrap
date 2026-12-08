using System;
using CliFx.Activation;

namespace CliWrap.Tests.Dummy.Commands.Shared;

internal class LineBreakInputConverter : ScalarInputConverter<LineBreak>
{
    public override LineBreak Convert(string? rawValue)
    {
        if (string.Equals(rawValue, "lf", StringComparison.OrdinalIgnoreCase))
            return LineBreak.LineFeed;
        if (string.Equals(rawValue, "cr", StringComparison.OrdinalIgnoreCase))
            return LineBreak.CaretReturn;
        if (string.Equals(rawValue, "crlf", StringComparison.OrdinalIgnoreCase))
            return LineBreak.CaretReturnLineFeed;

        return Enum.Parse<LineBreak>(rawValue, true);
    }
}
