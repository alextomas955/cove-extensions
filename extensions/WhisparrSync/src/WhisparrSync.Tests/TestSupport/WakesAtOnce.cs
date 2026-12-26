namespace WhisparrSync.Tests.TestSupport;

/// <summary>A clock whose every wait is over as soon as it begins.</summary>
internal sealed class WakesAtOnce : TimeProvider
{
    public override ITimer CreateTimer(
        TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        => System.CreateTimer(callback, state, TimeSpan.Zero, period);
}
