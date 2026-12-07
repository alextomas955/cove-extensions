namespace WhisparrSync.Import;

internal enum BackstopPassOutcome
{
    NotConfigured,

    // No mark was stored, so the pass recorded where history ends and imported nothing.
    FirstConnect,

    Walked,

    RefusedUnreadableAnswer,

    // A page's records were not in an order this product understands, so it imported from none.
    RefusedPageOrder,

    RefusedUnreachable,
}

// Contained counts records the ingest could not take at all.
internal sealed record BackstopPassResult(
    BackstopPassOutcome Outcome,
    DateTimeOffset? Watermark,
    int Contained);

// One walk back through a Whisparr instance's import history. It reads and only reads: no method it
// reaches can make the instance search for, download, move or delete anything.
internal interface IBackstopPass
{
    Task<BackstopPassResult> RunAsync(CancellationToken ct);
}
