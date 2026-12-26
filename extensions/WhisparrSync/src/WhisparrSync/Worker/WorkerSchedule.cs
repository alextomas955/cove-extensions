using System.Globalization;

namespace WhisparrSync.Worker;

/// <summary>How often the background worker wakes, and how often a wake reads Whisparr's history.</summary>
internal static class WorkerSchedule
{
    /// <summary>How long after one pass over Whisparr's history the next one runs.</summary>
    internal static readonly TimeSpan PassInterval = TimeSpan.FromMinutes(15);

    private const int StandardWakeSeconds = 30;

    /// <summary>The time between two wakes.</summary>
    /// <remarks>
    /// Thirty seconds, unless <c>WHISPARRSYNC_WORKER_PERIOD_SECONDS</c> names fewer. That variable is
    /// for the browser tests, which otherwise wait thirty seconds for each thing the worker does.
    /// </remarks>
    internal static TimeSpan WakePeriod { get; } = TimeSpan.FromSeconds(
        WakeSecondsFrom(Environment.GetEnvironmentVariable("WHISPARRSYNC_WORKER_PERIOD_SECONDS")));

    // Only downward, so nothing an operator sets can make the worker wake less often.
    internal static int WakeSecondsFrom(string? named)
        => int.TryParse(named, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            && seconds is >= 1 and < StandardWakeSeconds
                ? seconds
                : StandardWakeSeconds;
}
