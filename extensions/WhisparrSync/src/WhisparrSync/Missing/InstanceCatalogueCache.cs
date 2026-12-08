using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

/// <summary>
/// Holds the catalogue last read from the instance, so the count beside a tab, the page under it and
/// a page turn are one read rather than three.
/// </summary>
// One slot, so what is held is bounded by a single entity's catalogue and not by how many entities a
// reader visits. Nothing per scene is written to IExtensionStore, where a per-scene value would be
// serialized into the host's bulk data route.
//
// The entry expires on its own rather than being invalidated by a writer: this extension is never
// told what the instance holds, so an entry with no expiry could stay wrong until the host restarted.
//
// What the entry holds is one instance's own row ids, which no other instance answers to, listed
// under identifiers one metadata source issued. So the instance and the source it was read under are
// part of what identifies it, rather than the entry being dropped when
// a connection is saved: a read already in flight when the save lands would put the old instance's
// rows back afterwards.
internal sealed class InstanceCatalogueCache(TimeProvider clock)
{
    // Long enough to cover one reader's page turns, short enough that a scene added in Whisparr
    // shows up on a deliberate refresh.
    internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    private readonly Lock _gate = new();

    private (string Instance, MetadataSource Source, WhisparrEntityKind Kind,
        string ForeignId, DateTimeOffset HeldAt,
        IReadOnlyList<WhisparrCatalogueScene> Scenes)? _held;

    internal IReadOnlyList<WhisparrCatalogueScene>? Held(
        WhisparrBinding binding, MetadataSource source, WhisparrEntityKind kind, string foreignId)
    {
        ArgumentNullException.ThrowIfNull(binding);

        lock (_gate)
        {
            return _held is { } entry
                && string.Equals(entry.Instance, binding.Instance, StringComparison.Ordinal)
                && entry.Source == source
                && entry.Kind == kind
                && string.Equals(entry.ForeignId, foreignId, StringComparison.Ordinal)
                && clock.GetUtcNow() - entry.HeldAt < Lifetime
                    ? entry.Scenes
                    : null;
        }
    }

    internal void Hold(
        WhisparrBinding binding,
        MetadataSource source,
        WhisparrEntityKind kind,
        string foreignId,
        IReadOnlyList<WhisparrCatalogueScene> scenes)
    {
        ArgumentNullException.ThrowIfNull(binding);

        lock (_gate)
        {
            _held = (binding.Instance, source, kind, foreignId, clock.GetUtcNow(), scenes);
        }
    }

    // The instance's own list for one entity, answered from the slot where it holds that list.
    internal async Task<WhisparrEntityCatalogue> ReadAsync(
        WhisparrBinding binding,
        IWhisparrClient instance,
        MetadataSource source,
        WhisparrEntityKind kind,
        string foreignId,
        ILogger log,
        CancellationToken ct)
    {
        if (Held(binding, source, kind, foreignId) is { } held)
        {
            return WhisparrEntityCatalogue.Listing(held);
        }

        var answered = await ReadUnheldAsync(instance, kind, foreignId, log, ct).ConfigureAwait(false);
        if (answered.Scenes is { } scenes)
        {
            Hold(binding, source, kind, foreignId, scenes);
        }

        return answered;
    }

    // The instance's own list as it stands now, past the slot and without filling it. A run that
    // writes decides what to flip from this: a held copy can predate a row the instance gained
    // since. What a writer read predates its own writes, so it is not held for a page to draw from.
    //
    // The read raises where no whole answer arrived, so the failure is contained here and answered
    // as not reached.
    internal static async Task<WhisparrEntityCatalogue> ReadUnheldAsync(
        IWhisparrClient instance,
        WhisparrEntityKind kind,
        string foreignId,
        ILogger log,
        CancellationToken ct)
    {
        try
        {
            return await instance.ReadEntityCatalogueAsync(kind, foreignId, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (
            failure is HttpRequestException or IOException
            || (failure is TaskCanceledException && !ct.IsCancellationRequested))
        {
            WhisparrSyncLog.SceneStatusReadContained(log, WhisparrSyncLog.Classify(failure));
            return WhisparrEntityCatalogue.Refused(WhisparrCatalogueRefusal.NotReached);
        }
    }

    /// <summary>Drops what is held, so the next read reaches the instance.</summary>
    internal void Forget()
    {
        lock (_gate)
        {
            _held = null;
        }
    }
}
