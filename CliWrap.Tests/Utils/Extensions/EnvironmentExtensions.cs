using System;
using System.IO;
using PowerKit;

namespace CliWrap.Tests.Utils.Extensions;

internal static class EnvironmentExtensions
{
    extension(Environment)
    {
        public static IDisposable SetTempEnvironmentVariable(string name, string? value)
        {
            var lastValue = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);

            return Disposable.Create(() => Environment.SetEnvironmentVariable(name, lastValue));
        }

        public static IDisposable SetTempCurrentDirectory(string path)
        {
            var lastPath = Directory.GetCurrentDirectory();
            Directory.SetCurrentDirectory(path);

            return Disposable.Create(() => Directory.SetCurrentDirectory(lastPath));
        }

        public static IDisposable ExtendPath(string path, bool prepend = false) =>
            SetTempEnvironmentVariable(
                "PATH",
                prepend
                    ? path + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH")
                    : Environment.GetEnvironmentVariable("PATH") + Path.PathSeparator + path
            );
    }
}
