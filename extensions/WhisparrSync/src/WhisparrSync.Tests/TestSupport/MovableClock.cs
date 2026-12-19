namespace WhisparrSync.Tests.TestSupport;

// A clock a test moves by hand. Nothing here waits on a timer.
internal sealed class MovableClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
