using System;
using System.Collections.Generic;
using System.IO;
using PowerKit.Extensions;

namespace CliWrap.Utils.Extensions;

internal static class EnvironmentExtensions
{
    extension(Environment)
    {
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

            // System directories are also searched on Windows
            // https://learn.microsoft.com/windows/win32/api/processthreadsapi/nf-processthreadsapi-createprocessw
            if (OperatingSystem.IsWindows())
            {
                yield return Environment.SystemDirectory;
                yield return Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            }

            // Directories on the PATH
            if (Environment.GetEnvironmentVariable("PATH")?.Split(Path.PathSeparator) is { } paths)
            {
                foreach (var path in paths)
                {
                    if (string.IsNullOrWhiteSpace(path))
                        continue;

                    yield return path;
                }
            }
        }
    }
}
