using System.Collections.Concurrent;
using WhisparrSync.Contracts;

namespace WhisparrSync.Library;

/// <summary>
/// Holds what the last count found for each connected instance, so a reader who leaves the page and
/// comes back reaches the result they already paid for.
/// </summary>
// A singleton, bounded by construction: one fixed-size entry per instance address. Nothing per
// scene joins it, and nothing here is written to IExtensionStore, where a per-scene value would be
// serialized into the host's bulk data route and break the settings page.
// A library run forgets every entry when it is enqueued and counts again when it ends. A count
// after a run that could not finish is held as an entry with no counts, so the page can say so.
// Nothing tells this extension when Whisparr or the library changes otherwise, so an entry also
// expires on its own, and the page states the age of every count it shows.
internal sealed class SyncPreviewCache(TimeProvider clock)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);

    private readonly ConcurrentDictionary<
        string, (DateTimeOffset HeldAt, SyncPreviewView? Counts)> _entries =
            new(StringComparer.OrdinalIgnoreCase);

    internal SyncPreviewView? Held(string instance) => InDate(instance)?.Counts;

    internal bool RecountFailed(string instance) => InDate(instance) is { Counts: null };

    internal void Hold(string instance, SyncPreviewView counts)
        => _entries[instance] = (clock.GetUtcNow(), counts);

    internal void HoldRecountFailure(string instance)
        => _entries[instance] = (clock.GetUtcNow(), null);

    internal void Forget() => _entries.Clear();

    private (DateTimeOffset HeldAt, SyncPreviewView? Counts)? InDate(string instance)
        => _entries.TryGetValue(instance, out var entry)
            && clock.GetUtcNow() - entry.HeldAt < Lifetime
                ? entry
                : null;
}
