namespace WhisparrSync.Import;

// The refusal the last backstop pass ended in, so a refusal that repeats on every pass is logged at
// warning once. A singleton because a pass is resolved per scope. It holds one value however large
// the library is, and only the worker's passes touch it, which never overlap.
internal sealed class BackstopRefusalTrail
{
    private Refusal? _last;

    // True where this refusal differs from the last pass's, including the same refusal at another
    // host.
    public bool Starts(BackstopPassOutcome outcome, string host)
    {
        var refusal = new Refusal(outcome, host);
        var starts = refusal != _last;
        _last = refusal;
        return starts;
    }

    // True where the last pass was refused.
    public bool Ends()
    {
        var ended = _last is not null;
        _last = null;
        return ended;
    }

    private sealed record Refusal(BackstopPassOutcome Outcome, string Host);
}
