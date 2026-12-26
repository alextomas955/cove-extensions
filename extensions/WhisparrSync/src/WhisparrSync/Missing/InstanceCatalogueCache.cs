using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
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
        WhisparrEntityCatalogue Answer)? _held;

    // How many times what is held was dropped. A read that a drop overtook describes the instance
    // from before the write the drop followed, so it is not held.
    private int _dropped;

    internal WhisparrEntityCatalogue? Held(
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
                    ? entry.Answer
                    : null;
        }
    }

    internal void Hold(
        WhisparrBinding binding,
        MetadataSource source,
        WhisparrEntityKind kind,
        string foreignId,
        WhisparrEntityCatalogue answer)
    {
        ArgumentNullException.ThrowIfNull(binding);

        lock (_gate)
        {
            _held = (binding.Instance, source, kind, foreignId, clock.GetUtcNow(), answer);
        }
    }

    // The instance's own list for one entity, answered from the slot where it holds that list. A list
    // too large to read is held as that refusal: the instance answers the same list again, and each
    // read of it streams the whole list to refuse it.
    internal async Task<WhisparrEntityCatalogue> ReadAsync(
        WhisparrBinding binding,
        WhisparrInstance instance,
        MetadataSource source,
        WhisparrEntityKind kind,
        string foreignId,
        ILogger log,
        CancellationToken ct)
    {
        if (Held(binding, source, kind, foreignId) is { } held)
        {
            return held;
        }

        var dropped = Volatile.Read(ref _dropped);
        var answered = await ReadUnheldAsync(instance, kind, foreignId, log, ct).ConfigureAwait(false);
        if (answered.Refusal is WhisparrCatalogueRefusal.None or WhisparrCatalogueRefusal.TooLargeToRead)
        {
            lock (_gate)
            {
                if (_dropped == dropped)
                {
                    Hold(binding, source, kind, foreignId, answered);
                }
            }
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
        WhisparrInstance instance,
        WhisparrEntityKind kind,
        string foreignId,
        ILogger log,
        CancellationToken ct)
    {
        try
        {
            return await instance.ReadEntityCatalogueAsync(kind, foreignId, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.WorksReadContained(log, WhisparrSyncLog.Classify(failure));
            return WhisparrEntityCatalogue.Refused(WhisparrCatalogueRefusal.NotReached);
        }
    }

    /// <summary>Drops what is held, so the next read reaches the instance.</summary>
    internal void Forget()
    {
        lock (_gate)
        {
            _held = null;
            _dropped++;
        }
    }
}
