using System.Collections.Concurrent;
using WhisparrSync.Contracts;

namespace WhisparrSync.Library;

/// <summary>
/// Holds what the last count found for each connected instance, so a reader who leaves the page and
/// comes back reaches the result they already paid for.
/// </summary>
// A singleton, bounded by construction: one entry per instance address, each four integers and an
// instant. Nothing per scene joins it, and nothing here is written to IExtensionStore, where a
// per-scene value would be serialized into the host's bulk data route and break the settings page.
// The entry expires on its own rather than being invalidated by a writer. This extension is never
// told what the instance holds, so a reading with no expiry could stay wrong until the host
// restarted.
internal sealed class SyncPreviewCache(TimeProvider clock)
{
    // A count older than this is not answered, so no stale count is shown without its age.
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<
        string, (DateTimeOffset HeldAt, SyncPreviewView Counts)> _entries =
            new(StringComparer.OrdinalIgnoreCase);

    internal SyncPreviewView? Held(string instance)
        => _entries.TryGetValue(instance, out var entry)
            && clock.GetUtcNow() - entry.HeldAt < Lifetime
                ? entry.Counts
                : null;

    internal void Hold(string instance, SyncPreviewView counts)
        => _entries[instance] = (clock.GetUtcNow(), counts);
}
