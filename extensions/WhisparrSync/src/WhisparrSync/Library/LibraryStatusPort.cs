using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Monitoring;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Library;

// Nothing is enumerated: each read names only the cards the caller asked about, so a page costs the
// same whatever the catalogue holds. A contained failure writes one line naming its classification
// and the host, so a page of badges that drew nothing leaves a trace.
internal sealed class LibraryStatusPort(IEntityIdentityPort identities, ILogger<LibraryStatusPort> log)
{
    // Costs one read for the whole page, bounded by the caller's set and never by what the instance
    // holds; a card the library names no usable identifier for is not asked about. The instance
    // arrives per call, not per construction: the connection is a stored setting, so an instance
    // held from construction would predate it. A dropped read is reported apart from the readings, a
    // card the instance answered and established nothing about looking exactly like one whose read
    // dropped.
    public async Task<(IReadOnlyList<LibraryStatusRow> Rows, bool AnyReadDropped)>
        ReadEntityCardsAsync(
            IWhisparrClient reading,
            WhisparrEntityKind kind,
            WhisparrBinding binding,
            MetadataSource source,
            IReadOnlyList<int> coveIds,
            CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(coveIds);

        var named = new List<(int CoveId, string? ForeignId)>(coveIds.Count);
        foreach (var coveId in coveIds)
        {
            var identity = await identities.ResolveAsync(kind, coveId, source, ct)
                .ConfigureAwait(false);
            named.Add((coveId, identity.ForeignId));
        }

        List<string> asked = [.. named.Select(row => row.ForeignId).OfType<string>().Distinct()];
        var held = await BatchedAsync(
                binding, asked, () => reading.ReadHeldEntitiesAsync(kind, asked, ct), ct)
            .ConfigureAwait(false);

        var rows = new List<LibraryStatusRow>(coveIds.Count);
        foreach (var (coveId, foreignId) in named)
        {
            // A library naming no single identifier in the connected namespace answers null rather
            // than a state: no state in the vocabulary means "cannot be asked about".
            rows.Add(new LibraryStatusRow(
                coveId,
                foreignId is null ? null : EntityReading(held, foreignId)));
        }

        return (rows, held is null);
    }

    // An identifier the answer carries no row for is the instance stating it holds none. Never
    // excluded on this path: the exclusion list this product reads names scenes only, so a true here
    // would be a fact no instance answered. A read that dropped establishes nothing.
    private static LibraryCardReading EntityReading(
        IReadOnlyDictionary<string, WhisparrHeldCard>? held, string foreignId)
    {
        if (held is null)
        {
            return new LibraryCardReading(false, null, null);
        }

        return held.TryGetValue(foreignId, out var card)
            ? new LibraryCardReading(false, true, card.Monitored)
            : new LibraryCardReading(false, false, null);
    }

    // Costs one exclusion read for the whole set and one batch read for the page. The exclusion read
    // comes first, a scene that is both excluded and unheld reading as excluded.
    public async Task<(IReadOnlyDictionary<int, LibraryCardReading> Readings, bool AnyReadDropped)>
        ReadSceneCardsAsync(
            IWhisparrClient reading,
            WhisparrBinding binding,
            IReadOnlyList<LibraryCardIdentity> identities,
            CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(identities);

        // An exclusion list that did not arrive whole drops the read: every card would otherwise
        // carry a stated "not excluded" that no answer supports.
        var excluded = await reading
            .ReduceExclusionsAsync([.. identities.Select(identity => identity.RemoteId)], ct)
            .ConfigureAwait(false);

        List<string> asked = [.. identities.Select(identity => identity.RemoteId).Distinct()];
        var held = await BatchedAsync(
                binding, asked, () => reading.ReadHeldSceneCardsAsync(asked, ct), ct)
            .ConfigureAwait(false);

        var readings = new Dictionary<int, LibraryCardReading>(identities.Count);
        foreach (var identity in identities)
        {
            var onList = excluded.Excluded.Contains(identity.RemoteId);
            if (held is null)
            {
                readings[identity.CoveId] = new LibraryCardReading(onList, null, null);
                continue;
            }

            // A scene the answer carries no row for is held by no entry, and by the same answer
            // carries no file either.
            readings[identity.CoveId] = held.TryGetValue(identity.RemoteId, out var card)
                ? new LibraryCardReading(onList, true, card.Monitored, card.HasFile)
                : new LibraryCardReading(onList, false, null, false);
        }

        return (readings, held is null || !excluded.ReadCompleted);
    }

    // One read for the whole page, null where it dropped. A contained failure reports no card rather
    // than sending a read per card behind it: the page would then cost what the batch was there to
    // avoid, against an instance that just failed.
    private async Task<IReadOnlyDictionary<string, WhisparrHeldCard>?> BatchedAsync(
        WhisparrBinding binding,
        List<string> asked,
        Func<Task<IReadOnlyDictionary<string, WhisparrHeldCard>>> read,
        CancellationToken ct)
    {
        if (asked.Count == 0)
        {
            return new Dictionary<string, WhisparrHeldCard>(StringComparer.Ordinal);
        }

        try
        {
            return await read().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception failure)
            when (failure is HttpRequestException or IOException or TaskCanceledException)
        {
            Contained(binding, failure);
            return null;
        }
    }

    // One line per contained failure, naming its classification and the host, so a page of badges
    // that drew nothing leaves a trace.
    private void Contained(WhisparrBinding binding, Exception failure)
        => WhisparrSyncLog.MonitoringRequestContained(
            log, WhisparrSyncLog.Classify(failure), binding.BaseAddress.Host);
}
