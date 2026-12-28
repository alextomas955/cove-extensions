namespace WhisparrSync.Tests.TestSupport;

/// <summary>Ends every wait at once, after what a case says happens during it.</summary>
internal sealed class WaitingClock : TimeProvider
{
    public Func<Task>? OnWait { get; set; }

    public TimeSpan Ahead { get; set; }

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Ahead;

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
