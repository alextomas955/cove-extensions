using WhisparrSync.Contracts;

namespace WhisparrSync.Syncing;

/// <summary>
/// Holds what the last count found for each Whisparr address, so a user who comes back to the page
/// does not have to count again. Also holds how far a running count is.
/// </summary>
// Register it as a singleton. A library run forgets every entry when it is enqueued and counts
// again when it ends. A count that could not finish is held too, so that every page can say so: one
// after a run as an entry with no counts, any other beside the counts before it. Nothing else tells
// this extension that Whisparr or the library changed, so an entry also expires. Counts expire by
// their own age, because a failure holds them again.
internal sealed class SyncPreviewCache(TimeProvider clock)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);

    private readonly ExpiringStore<string, LastCount> _counts =
        new(clock, StringComparer.OrdinalIgnoreCase);

    /// <summary>How far the count that runs has come, or null.</summary>
    internal SyncProgress? Counting { get; set; }

    internal SyncPreviewView? Held(string instance)
        => _counts.TryGet(instance, out var last)
            && last.Counts is { } counted
            && clock.GetUtcNow() - counted.CountedAt < Lifetime
                ? counted
                : null;

    internal bool RecountFailed(string instance)
        => _counts.TryGet(instance, out var last) && last is { Counts: null, Failed: false };

    internal bool CountFailed(string instance)
        => _counts.TryGet(instance, out var last) && last.Failed;

    internal void Hold(string instance, SyncPreviewView counts)
        => _counts.Set(instance, new LastCount(counts, Failed: false), Lifetime);

    internal void HoldRecountFailure(string instance)
        => _counts.Set(instance, new LastCount(null, Failed: false), Lifetime);

    internal void HoldCountFailure(string instance)
        => _counts.Set(instance, new LastCount(Held(instance), Failed: true), Lifetime);

    internal void Forget() => _counts.RemoveWhere((_, _) => true);

    private sealed record LastCount(SyncPreviewView? Counts, bool Failed);
}
