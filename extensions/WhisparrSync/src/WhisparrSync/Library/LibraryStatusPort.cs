using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Identity;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Library;

internal sealed class LibraryStatusPort(EntityIdentityPort identities, DownloadedMoviePort movies)
{
    // Dropped is why a read gave no usable answer, and None where every read answered. It is
    // reported apart from the readings, because a card Whisparr established nothing about looks the
    // same as one whose read dropped.
    public async Task<(IReadOnlyList<LibraryStatusRow> Rows, LibraryStatusRefusalKind Dropped)>
        ReadEntityCardsAsync(
            WhisparrInstance reading,
            WhisparrEntityKind kind,
            MetadataSource source,
            IReadOnlyList<int> coveIds,
            CancellationToken ct)
    {
        var named = await identities.ResolveEachAsync(kind, coveIds, source, ct).ConfigureAwait(false);

        List<string> asked =
            [.. coveIds.Select(coveId => named[coveId].Value).OfType<string>().Distinct()];
        var read = await reading.ReadHeldEntitiesAsync(kind, asked, ct).ConfigureAwait(false);

        var rows = new List<LibraryStatusRow>(coveIds.Count);
        foreach (var coveId in coveIds)
        {
            rows.Add(new LibraryStatusRow(
                coveId,
                named[coveId].Value is { } foreignId ? EntityReading(read.Value, foreignId) : null));
        }

        return (rows, read.Value is null ? RefusalOf(read) : LibraryStatusRefusalKind.None);
    }

    // Never excluded, because Whisparr's exclusion list names scenes only.
    private static LibraryCardReading EntityReading(
        IReadOnlyDictionary<string, WhisparrHeldCard>? held, string foreignId)
        => new(HeldStateOf(held, foreignId));

    // No row in an answer means Whisparr holds no entry. A read that dropped establishes nothing,
    // and so does a row with no monitored flag.
    private static WhisparrEntityState HeldStateOf(
        IReadOnlyDictionary<string, WhisparrHeldCard>? held, string id)
    {
        if (held is null)
        {
            return WhisparrEntityState.StatusUnknown;
        }

        return held.TryGetValue(id, out var card) ? card.State : WhisparrEntityState.NotAdded;
    }

    // The exclusions decide first, so a scene that is both excluded and not held reads as excluded.
    public static async Task<(IReadOnlyDictionary<int, LibraryCardReading> Readings, LibraryStatusRefusalKind Dropped)>
        ReadSceneCardsAsync(
            WhisparrInstance reading,
            IReadOnlyList<(int CoveId, string RemoteId)> identities,
            CancellationToken ct)
    {
        // Without the whole exclusion list, every card would say "not excluded" with nothing to
        // support it.
        var excluded = await reading
            .ReduceExclusionsAsync([.. identities.Select(identity => identity.RemoteId)], ct)
            .ConfigureAwait(false);

        List<string> asked = [.. identities.Select(identity => identity.RemoteId).Distinct()];
        var read = await reading.ReadHeldSceneCardsAsync(asked, ct).ConfigureAwait(false);
        var held = read.Value;

        var readings = new Dictionary<int, LibraryCardReading>(identities.Count);
        foreach (var identity in identities)
        {
            var state = excluded.Value switch
            {
                null => WhisparrEntityState.StatusUnknown,
                { } listed when listed.Contains(identity.RemoteId) => WhisparrEntityState.Excluded,
                _ => HeldStateOf(held, identity.RemoteId),
            };

            bool? inLibrary = null;
            if (held is not null)
            {
                inLibrary = held.TryGetValue(identity.RemoteId, out var card) ? card.HasFile : false;
            }
            readings[identity.CoveId] = new LibraryCardReading(state, inLibrary);
        }

        return (readings, DroppedOver(excluded, read));
    }

    /// <summary>The cards among <paramref name="coveIds"/> that are movies. The rest have no reading.</summary>
    // Whether Whisparr excludes a movie is not read. The card of an excluded movie says only whether it is
    // monitored, and Whisparr can still monitor it.
    public async Task<(IReadOnlyDictionary<int, LibraryCardReading> Readings, LibraryStatusRefusalKind Dropped)>
        ReadMovieCardsAsync(WhisparrInstance reading, IReadOnlyList<int> coveIds, CancellationToken ct)
    {
        var stored = await movies.OfVideosAsync(coveIds, ct).ConfigureAwait(false);
        var read = await reading
            .ReadMoviesAsync([.. stored.Values.Select(movie => movie.AskedOf(reading.Binding)).Distinct()], ct)
            .ConfigureAwait(false);
        return (
            stored.ToDictionary(movie => movie.Key, movie => ReadingOf(movie.Value.AskedOf(reading.Binding))),
            read.Value is null ? RefusalOf(read) : LibraryStatusRefusalKind.None);

        LibraryCardReading ReadingOf(AskedMovie movie)
        {
            if (read.Value is not { } held)
            {
                return new LibraryCardReading(WhisparrEntityState.StatusUnknown);
            }

            return held.TryGetValue(movie, out var found)
                ? new LibraryCardReading(found.Card.State, found.Card.HasFile)
                : new LibraryCardReading(WhisparrEntityState.NotAdded, false);
        }
    }

    // An answer to either read shows that Whisparr is running, so a refusal outranks a read that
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

    internal static LibraryStatusRefusalKind RefusalOf(WhisparrAnswer answer)
        => answer switch
        {
            { NotAnswered: true } => LibraryStatusRefusalKind.InstanceUnreachable,
            { Outcome: WhisparrOutcome.KeyRejected } => LibraryStatusRefusalKind.KeyRejected,
            _ => LibraryStatusRefusalKind.InstanceRefused,
        };
}
