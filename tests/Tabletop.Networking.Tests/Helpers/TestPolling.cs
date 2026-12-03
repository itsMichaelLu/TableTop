using System.Diagnostics;

namespace TableTop.Networking.Tests.Helpers;

internal static class TestPolling
{
    public static void PumpUntil(Action pump, Func<bool> condition, int timeoutMilliseconds, string timeoutMessage)
    {
        var stopwatch = Stopwatch.StartNew();
        while (true)
        {
            pump();
            if (condition())
                return;
            if (stopwatch.ElapsedMilliseconds >= timeoutMilliseconds)
                throw new TimeoutException(timeoutMessage);
            Thread.Sleep(5);
        }
    }

    public static void PumpFor(Action pump, int milliseconds)
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.ElapsedMilliseconds < milliseconds)
        {
            pump();
            Thread.Sleep(5);
        }
    }
}
