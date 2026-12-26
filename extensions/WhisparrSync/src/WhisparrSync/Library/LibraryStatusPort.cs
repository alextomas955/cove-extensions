using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Monitoring;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Library;

// Nothing is enumerated: each read names only the cards the caller asked about, so a page costs the
// same whatever the catalogue holds.
internal sealed class LibraryStatusPort(EntityIdentityPort identities)
{
    // Costs one read for the whole page, bounded by the caller's set and never by what the instance
    // holds; a card the library names no usable identifier for is not asked about. The instance
    // arrives per call, not per construction: the connection is a stored setting, so an instance
    // held from construction would predate it. A dropped read is reported apart from the readings, a
    // card the instance answered and established nothing about looking exactly like one whose read
    // dropped. Dropped is why, and None where every read answered.
    public async Task<(IReadOnlyList<LibraryStatusRow> Rows, LibraryStatusRefusalKind Dropped)>
        ReadEntityCardsAsync(
            WhisparrInstance reading,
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
        var read = await reading.ReadHeldEntitiesAsync(kind, asked, ct).ConfigureAwait(false);

        var rows = new List<LibraryStatusRow>(coveIds.Count);
        foreach (var (coveId, foreignId) in named)
        {
            // A library naming no single identifier in the connected namespace answers null rather
            // than a state: no state in the vocabulary means "cannot be asked about".
            rows.Add(new LibraryStatusRow(
                coveId,
                foreignId is null ? null : EntityReading(read.Value, foreignId)));
        }

        return (rows, read.Value is null ? RefusalOf(read) : LibraryStatusRefusalKind.None);
    }

    // Never excluded on this path: the exclusion list this product reads names scenes only, so an
    // exclusion here would be a fact no instance answered.
    private static LibraryCardReading EntityReading(
        IReadOnlyDictionary<string, WhisparrHeldCard>? held, string foreignId)
        => new(EntityStateProjector.StateOf(false, HeldStateOf(held, foreignId)));

    // An identifier the answer carries no row for is the instance stating it holds none. A read that
    // dropped establishes nothing, and so does a row carrying no monitored flag.
    private static MissingSceneState HeldStateOf(
        IReadOnlyDictionary<string, WhisparrHeldCard>? held, string id)
    {
        if (held is null)
        {
            return MissingSceneState.StatusUnknown;
        }

        if (!held.TryGetValue(id, out var card))
        {
            return MissingSceneState.NotAdded;
        }

        return card.Monitored switch
        {
            true => MissingSceneState.Monitored,
            false => MissingSceneState.Unmonitored,
            null => MissingSceneState.StatusUnknown,
        };
    }

    // Costs one exclusion read for the whole set and one batch read for the page. The exclusion read
    // comes first, a scene that is both excluded and unheld reading as excluded.
    public static async Task<(IReadOnlyDictionary<int, LibraryCardReading> Readings, LibraryStatusRefusalKind Dropped)>
        ReadSceneCardsAsync(
            WhisparrInstance reading,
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
        var read = await reading.ReadHeldSceneCardsAsync(asked, ct).ConfigureAwait(false);
        var held = read.Value;

        var readings = new Dictionary<int, LibraryCardReading>(identities.Count);
        foreach (var identity in identities)
        {
            var state = excluded.Value is { } listed
                ? EntityStateProjector.StateOf(
                    listed.Contains(identity.RemoteId), HeldStateOf(held, identity.RemoteId))
                : EntityStateProjector.StateOf(false, MissingSceneState.StatusUnknown);

            // A scene the answer carries no row for is held by no entry, and by the same answer
            // carries no file either. A read that dropped establishes no file.
            bool? inLibrary = null;
            if (held is not null)
            {
                inLibrary = held.TryGetValue(identity.RemoteId, out var card) ? card.HasFile : false;
            }
            readings[identity.CoveId] = new LibraryCardReading(state, inLibrary);
        }

        return (readings, DroppedOver(excluded, read));
    }

    // An answer to either read shows the instance is running, so a refusal outranks a read that
    // reached nothing.
    private static LibraryStatusRefusalKind DroppedOver(WhisparrAnswer excluded, WhisparrAnswer batch)
    {
        static LibraryStatusRefusalKind Of(WhisparrAnswer read)
            => read.Outcome is WhisparrOutcome.Accepted ? LibraryStatusRefusalKind.None : RefusalOf(read);

        return excluded.Outcome is WhisparrOutcome.Accepted
            || Of(batch) is LibraryStatusRefusalKind.KeyRejected or LibraryStatusRefusalKind.InstanceRefused
                ? Of(batch)
                : Of(excluded);
    }

    // Why a read that gave nothing usable gave nothing.
    internal static LibraryStatusRefusalKind RefusalOf(WhisparrAnswer answer)
        => answer switch
        {
            { NotAnswered: true } => LibraryStatusRefusalKind.InstanceUnreachable,
            { Outcome: WhisparrOutcome.KeyRejected } => LibraryStatusRefusalKind.KeyRejected,
            _ => LibraryStatusRefusalKind.InstanceRefused,
        };
}
