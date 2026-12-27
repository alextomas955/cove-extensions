using System.Globalization;

namespace WhisparrSync.Worker;

internal static class WorkerSchedule
{
    internal static readonly TimeSpan PassInterval = TimeSpan.FromMinutes(15);

    private const int StandardWakeSeconds = 30;

    /// <summary>
    /// Thirty seconds, unless <c>WHISPARRSYNC_WORKER_PERIOD_SECONDS</c> names fewer. That variable
    /// is for the browser tests.
    /// </summary>
    internal static TimeSpan WakePeriod { get; } = TimeSpan.FromSeconds(
        WakeSecondsFrom(Environment.GetEnvironmentVariable("WHISPARRSYNC_WORKER_PERIOD_SECONDS")));

    // Only downward, so the variable cannot make the worker wake less often.
    internal static int WakeSecondsFrom(string? named)
        => int.TryParse(named, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            && seconds is >= 1 and < StandardWakeSeconds
                ? seconds
                : StandardWakeSeconds;
}
