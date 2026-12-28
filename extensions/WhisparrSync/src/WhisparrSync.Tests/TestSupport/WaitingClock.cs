namespace WhisparrSync.Tests.TestSupport;

/// <summary>Ends every wait at once, after what a case says happens during it.</summary>
/// <remarks>What a run takes is measured as the time a case lets pass, so how fast this machine is
/// decides nothing.</remarks>
internal sealed class WaitingClock : TimeProvider
{
    public Func<Task>? OnWait { get; set; }

    public TimeSpan Ahead { get; set; }

    /// <summary>What passes each time the clock is read, which a sweep does once for each folder.</summary>
    public TimeSpan PassingAtEachRead { get; set; }

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => Ahead.Ticks;

    public override DateTimeOffset GetUtcNow()
    {
        Ahead += PassingAtEachRead;
        return base.GetUtcNow() + Ahead;
    }

    public override ITimer CreateTimer(
        TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        => base.CreateTimer(
            state => _ = EndAsync(callback, state), state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);

    private async Task EndAsync(TimerCallback callback, object? state)
    {
        if (OnWait is { } onWait)
        {
            OnWait = null;
            await onWait();
        }

        callback(state);
    }
}
