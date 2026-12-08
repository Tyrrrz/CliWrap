using System;

namespace CliWrap.Tests.Dummy.Commands.Shared;

internal static class LineBreakExtensions
{
    extension(LineBreak lineBreak)
    {
        public string ToLiteral() =>
            lineBreak switch
            {
                LineBreak.Default => Environment.NewLine,
                LineBreak.LineFeed => "\n",
                LineBreak.CaretReturn => "\r",
                LineBreak.CaretReturnLineFeed => "\r\n",
                _ => throw new ArgumentOutOfRangeException(),
            };
    }
}
