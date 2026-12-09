using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PowerKit.Extensions;

namespace CliWrap.Utils.Extensions;

internal static class EnvironmentExtensions
{
    extension(Environment)
    {
        public static IEnumerable<string> GetPathExtensions()
        {
            var pathExt = Environment.GetEnvironmentVariable("PATHEXT")?.NullIfWhiteSpace()
                // Default value on Windows, used if PATHEXT is not set
                ?? ".COM;.EXE;.BAT;.CMD;.VBS;.VBE;.JS;.JSE;.WSF;.WSH;.MSC";

            foreach (var extension in pathExt.Split(';'))
            {
                if (!string.IsNullOrWhiteSpace(extension))
                    yield return extension.Trim();
            }
        }

        public static IEnumerable<string> GetGlobalSearchDirectoryPaths()
        {
            if (!(Environment.GetEnvironmentVariable("PATH") is { } pathVariable))
                return [];

            IEnumerable<string> GetGlobalSearchDirectoryPathsOnUnix()
            {
                foreach (var path in pathVariable.Split(Path.PathSeparator))
                    yield return path;
            }

            IEnumerable<string> GetGlobalSearchDirectoryPathsOnWindows()
            {
                var buffer = new StringBuilder();
                var inQuotes = false;

                foreach (var ch in pathVariable)
                {
                    if (ch == '"')
                    {
                        inQuotes = !inQuotes;
                    }
                    else if (ch == Path.PathSeparator && !inQuotes)
                    {
                        yield return buffer.ToString();
                        buffer.Clear();
                    }
                    else
                    {
                        buffer.Append(ch);
                    }
                }

                yield return buffer.ToString();
            }

            return OperatingSystem.IsWindows()
                ? GetGlobalSearchDirectoryPathsOnWindows()
                : GetGlobalSearchDirectoryPathsOnUnix();
        }

        public static IEnumerable<string> GetProbeDirectoryPaths()
        {
            // Process directory
            if (
                Environment.ProcessPath?.NullIfWhiteSpace() is { } processPath
                && Path.GetDirectoryName(processPath)?.NullIfWhiteSpace() is { } processDirPath
            )
            {
                yield return processDirPath;
            }

            // Working directory
            yield return Directory.GetCurrentDirectory();

            // System directories are also searched on Windows. The order differs between CreateProcess and ShellExecute.
            // We follow the order used by CreateProcess to stay consistent with .NET's Process implementation.
            // https://learn.microsoft.com/windows/win32/shell/app-registration#finding-an-application-executable
            if (OperatingSystem.IsWindows())
            {
                yield return Environment.SystemDirectory;
                yield return Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            }

            // Directories on the PATH
            foreach (var path in GetGlobalSearchDirectoryPaths())
            {
                if (string.IsNullOrWhiteSpace(path))
                    continue;

                yield return path;
            }
        }
    }
}
