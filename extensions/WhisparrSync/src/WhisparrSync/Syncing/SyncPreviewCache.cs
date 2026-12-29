using WhisparrSync.Contracts;

namespace WhisparrSync.Syncing;

/// <summary>
/// Holds what the last count found for each Whisparr address, so a user who comes back to the page
/// does not have to count again. Also holds how far a running count is.
/// </summary>
// Register it as a singleton. A library run forgets every entry when it is enqueued and counts
// again when it ends. A count after a run that could not finish is held as an entry with no counts,
// so the page can say so. Nothing else tells this extension that Whisparr or the library changed,
// so an entry also expires.
internal sealed class SyncPreviewCache(TimeProvider clock)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);

    private readonly ExpiringStore<string, SyncPreviewView?> _counts =
        new(clock, StringComparer.OrdinalIgnoreCase);

    /// <summary>How far the count that runs has come, or null.</summary>
    internal SyncProgress? Counting { get; set; }

    internal SyncPreviewView? Held(string instance)
        => _counts.TryGet(instance, out var counts) ? counts : null;

    internal bool RecountFailed(string instance)
        => _counts.TryGet(instance, out var counts) && counts is null;

    internal void Hold(string instance, SyncPreviewView counts) => _counts.Set(instance, counts, Lifetime);

    internal void HoldRecountFailure(string instance) => _counts.Set(instance, null, Lifetime);

    internal void Forget() => _counts.RemoveWhere((_, _) => true);
}
