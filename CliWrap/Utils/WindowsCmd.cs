using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CliWrap.Builders;

namespace CliWrap.Utils;

internal static class WindowsCmd
{
    public static string FilePath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");

    public static bool IsScriptFilePath(string filePath)
    {
        var fileExtension = Path.GetExtension(filePath);

        return string.Equals(fileExtension, ".bat", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileExtension, ".cmd", StringComparison.OrdinalIgnoreCase);
    }

    // Splits a command line into arguments the way the C runtime does (and the way
    // ArgumentsBuilder.Escape(...) expects them to be read back).
    // https://learn.microsoft.com/cpp/c-language/parsing-c-command-line-arguments
    private static IEnumerable<string> SplitCommandLine(string commandLine)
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

    private static string EscapeArgument(string argument, bool forceQuotes = false)
    {
        // Implementation reference (the fix for CVE-2024-24576):
        // https://github.com/rust-lang/rust/blob/1.77.2/library/std/src/sys/pal/windows/args.rs#L280-L345
        // MIT License, The Rust Project Developers

        static bool NeedsQuotes(string argument)
        {
            // An empty argument would vanish, and a trailing backslash would escape a closing
            // quote the script adds itself (e.g. "%~1").
            if (argument.Length == 0 || argument[^1] == '\\')
                return true;

            // Rather than listing every character the shell treats specially, assume that
            // any ASCII symbol needs quoting unless it's known to be safe.
            foreach (var ch in argument)
            {
                if (char.IsControl(ch))
                    return true;

                if (ch <= 0x7F && !char.IsLetterOrDigit(ch) && "#$*+-./:?@\\_".IndexOf(ch) < 0)
                    return true;
            }

            return false;
        }

        var buffer = new StringBuilder();

        var quote = forceQuotes || NeedsQuotes(argument);
        if (quote)
            buffer.Append('"');

        // Every character, including each backslash, is appended once at the end of the loop.
        // So to double a run of N backslashes (needed only right before a quote, where the C
        // runtime reads 2N backslashes as N literal ones), it's enough to add N more.
        var backslashCount = 0;
        foreach (var ch in argument)
        {
            if (ch == '\\')
            {
                backslashCount++;
            }
            else
            {
                if (ch == '"')
                {
                    // Double the backslashes before an inner quote (N already appended + N here),
                    // then double the quote: the shell has no escape character inside quotes,
                    // but a doubled quote keeps it inside the quoted section and still reads
                    // as one quote in argv.
                    buffer.Append('\\', backslashCount).Append('"');
                }
                else if (ch is '%' or '\r')
                {
                    // %cd:~,% expands to an empty substring of the current directory,
                    // which keeps the shell from expanding a %VAR% that follows.
                    buffer.Append("%%cd:~,");
                }

                backslashCount = 0;
            }

            buffer.Append(ch);
        }

        // Same before the closing quote: the trailing backslashes are already appended once
        if (quote)
            buffer.Append('\\', backslashCount).Append('"');

        return buffer.ToString();
    }

    public static string FormatArguments(string targetFilePath, string arguments)
    {
        // The script path goes through the same escaping as the arguments, because cmd.exe
        // expands %VAR% in it too (a directory can be named "100%PATH%"). It's always quoted,
        // even when it has no special characters, so that cmd.exe reads it as a single file
        // path and not, for example, as an @-prefixed command. A Windows file name can't
        // contain a quote, so the quotes can't be broken out of.
        // Also, cmd.exe resolves a relative script path against the working directory of the command,
        // which may differ from the current directory of this process that the path was resolved against.
        // To keep the two consistent, the path is fully qualified here.
        var command = new ArgumentsBuilder()
            .Add(EscapeArgument(Path.GetFullPath(targetFilePath), true), false)
            .Add(SplitCommandLine(arguments).Select(a => EscapeArgument(a)), false)
            .Build();

        // The command after /c is wrapped in one more pair of quotes, which may look redundant.
        // When the text after /c starts with a quote, cmd.exe decides whether to keep the quotes
        // as they are or to remove the first and the last quote of the whole line. It only keeps
        // them if there are exactly two quotes, with whitespace and no special characters
        // (&<>()@^|) between them, and the text between them is the name of an executable file
        // (see "cmd /?").
        // Escaped arguments usually break those conditions, and then, without the extra pair,
        // cmd.exe would remove the opening quote of the script path and the closing quote of
        // the last argument. The extra pair makes the stripping always land on itself.
        // This is why ArgumentsBuilder.Escape(...) can't be used here: it would turn these
        // quotes into \", but cmd.exe doesn't treat backslash as an escape character.
        return new ArgumentsBuilder()
            .Add("/e:ON")
            .Add("/v:OFF")
            .Add("/d")
            .Add("/c")
            .Add($"\"{command}\"", false)
            .Build();
    }
}
