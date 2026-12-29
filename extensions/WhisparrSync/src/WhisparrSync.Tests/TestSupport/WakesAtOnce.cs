namespace WhisparrSync.Tests.TestSupport;

/// <summary>A clock whose every wait is over as soon as it begins.</summary>
internal sealed class WakesAtOnce : TimeProvider
{
    private long _slept;

    public override long GetTimestamp() => System.GetTimestamp() + Interlocked.Read(ref _slept);

    public override ITimer CreateTimer(
        TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Interlocked.Add(ref _slept, (long)(dueTime.TotalSeconds * TimestampFrequency));
        return System.CreateTimer(callback, state, TimeSpan.Zero, period);
    }
}
