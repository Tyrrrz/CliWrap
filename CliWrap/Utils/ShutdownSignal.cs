using System;
using System.Threading;

namespace CliWrap.Utils;

internal static class ShutdownSignal
{
    private static readonly CancellationTokenSource Cts = new();

    public static CancellationToken Token => Cts.Token;

    static ShutdownSignal() =>
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                // Callbacks run synchronously, so the processes are killed before the handler returns
                Cts.Cancel();
            }
            catch
            {
                // The process is exiting anyway, so there's nothing useful to do with the exception
            }
        };
}
