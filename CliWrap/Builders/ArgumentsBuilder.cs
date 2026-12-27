using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CliWrap.Builders;

/// <summary>
/// Builder that helps format command-line arguments.
/// </summary>
public partial class ArgumentsBuilder
{
    private static readonly IFormatProvider DefaultFormatProvider = CultureInfo.InvariantCulture;

    private readonly List<string> _arguments = new();

    /// <summary>
    /// Adds the specified value to the list of arguments.
    /// </summary>
    public ArgumentsBuilder Add(string value)
    {
        _arguments.Add(value);

        return this;
    }

    /// <summary>
    /// Adds the specified values to the list of arguments.
    /// </summary>
    public ArgumentsBuilder Add(IEnumerable<string> values)
    {
        foreach (var value in values)
            Add(value);

        return this;
    }

    /// <summary>
    /// Adds the specified value to the list of arguments.
    /// </summary>
    public ArgumentsBuilder Add(IFormattable value, IFormatProvider formatProvider) =>
        Add(value.ToString(null, formatProvider));

    /// <inheritdoc cref="Add(IFormattable, IFormatProvider)" />
    // TODO: (breaking change) remove in favor of the other overloads
    public ArgumentsBuilder Add(IFormattable value, CultureInfo cultureInfo) =>
        Add(value, (IFormatProvider)cultureInfo);

    /// <summary>
    /// Adds the specified value to the list of arguments.
    /// The value is converted to string using invariant culture.
    /// </summary>
    public ArgumentsBuilder Add(IFormattable value) => Add(value, DefaultFormatProvider);

    /// <summary>
    /// Adds the specified values to the list of arguments.
    /// </summary>
    public ArgumentsBuilder Add(IEnumerable<IFormattable> values, IFormatProvider formatProvider)
    {
        foreach (var value in values)
            Add(value, formatProvider);

        return this;
    }

    /// <inheritdoc cref="Add(IEnumerable{IFormattable}, IFormatProvider)" />
    // TODO: (breaking change) remove in favor of the other overloads
    public ArgumentsBuilder Add(IEnumerable<IFormattable> values, CultureInfo cultureInfo) =>
        Add(values, (IFormatProvider)cultureInfo);

    /// <summary>
    /// Adds the specified values to the list of arguments.
    /// The values are converted to strings using the invariant culture.
    /// </summary>
    public ArgumentsBuilder Add(IEnumerable<IFormattable> values) =>
        Add(values, DefaultFormatProvider);

    /// <summary>
    /// Builds the resulting list of arguments.
    /// </summary>
    public IReadOnlyList<string> Build() => _arguments.ToArray();
}

public partial class ArgumentsBuilder
{
    /// <summary>
    /// Escapes special characters (spaces, slashes, and quotes) in the specified string, ensuring that the output
    /// is correctly interpreted as a single argument when passed to a command-line application.
    /// </summary>
    /// <remarks>
    /// In most cases, you should not need to use this method, as <see cref="Command" /> passes arguments
    /// directly as a list without needing to escape them. This method is provided for advanced scenarios
    /// where you need to format a raw command-line string manually.
    /// </remarks>
    public static string Escape(string argument)
    {
        // Implementation reference:
        // https://github.com/dotnet/runtime/blob/9a50493f9f1125fda5e2212b9d6718bc7cdbc5c0/src/libraries/System.Private.CoreLib/src/System/PasteArguments.cs#L10-L79
        // MIT License, .NET Foundation

        // Short circuit if the argument is clean and doesn't need escaping
        if (argument.Length > 0 && argument.All(c => !char.IsWhiteSpace(c) && c != '"'))
            return argument;

        var buffer = new StringBuilder();

        buffer.Append('"');

        for (var i = 0; i < argument.Length; )
        {
            var c = argument[i++];

            if (c == '\\')
            {
                var backslashCount = 1;
                while (i < argument.Length && argument[i] == '\\')
                {
                    backslashCount++;
                    i++;
                }

                if (i == argument.Length)
                {
                    buffer.Append('\\', backslashCount * 2);
                }
                else if (argument[i] == '"')
                {
                    buffer.Append('\\', backslashCount * 2 + 1).Append('"');

                    i++;
                }
                else
                {
                    buffer.Append('\\', backslashCount);
                }
            }
            else if (c == '"')
            {
                buffer.Append('\\').Append('"');
            }
            else
            {
                buffer.Append(c);
            }
        }

        buffer.Append('"');

        return buffer.ToString();
    }

    /// <summary>
    /// Joins the specified arguments into a command-line string (the inverse of <see cref="Split" />).
    /// </summary>
    internal static string Serialize(IEnumerable<string> arguments) =>
        string.Join(" ", arguments.Select(Escape));

    /// <summary>
    /// Splits a command-line string into individual arguments using C-runtime parsing rules
    /// (the inverse of <see cref="Escape(string)" />).
    /// </summary>
    // https://learn.microsoft.com/cpp/c-language/parsing-c-command-line-arguments
    internal static IEnumerable<string> Split(string commandLine)
    {
        var buffer = new StringBuilder();
        var inArgument = false;
        var inQuotes = false;

        for (var i = 0; i < commandLine.Length; i++)
        {
            var ch = commandLine[i];

            if (ch == '\\')
            {
                var backslashCount = 1;
                while (i + 1 < commandLine.Length && commandLine[i + 1] == '\\')
                {
                    backslashCount++;
                    i++;
                }

                inArgument = true;

                if (i + 1 < commandLine.Length && commandLine[i + 1] == '"')
                {
                    // 2n backslashes and a quote: n backslashes, and the quote is a delimiter.
                    // 2n+1 backslashes and a quote: n backslashes and a literal quote.
                    buffer.Append('\\', backslashCount / 2);
                    if (backslashCount % 2 == 1)
                    {
                        buffer.Append('"');
                        i++;
                    }
                }
                else
                {
                    buffer.Append('\\', backslashCount);
                }
            }
            else if (ch == '"')
            {
                inArgument = true;

                // A doubled quote inside a quoted section is a literal quote.
                if (inQuotes && i + 1 < commandLine.Length && commandLine[i + 1] == '"')
                {
                    buffer.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            // Only space and tab separate arguments for the C runtime: other whitespace,
            // like a non-breaking space, stays part of the argument.
            else if (ch is ' ' or '\t' && !inQuotes)
            {
                if (inArgument)
                {
                    yield return buffer.ToString();
                    buffer.Clear();
                    inArgument = false;
                }
            }
            else
            {
                inArgument = true;
                buffer.Append(ch);
            }
        }

        if (inArgument)
            yield return buffer.ToString();
    }
}
