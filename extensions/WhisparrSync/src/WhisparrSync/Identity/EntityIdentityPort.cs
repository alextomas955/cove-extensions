using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Refusals;

namespace WhisparrSync.Identity;

/// <summary>
/// The only source of an identifier sent to Whisparr. No caller supplies one, so a caller cannot
/// aim the stored API key at an entity of its choosing.
/// </summary>
// Every read is narrowed on the indexed identifier column. A filter applied after loading would be
// linear in the library.
internal sealed class EntityIdentityPort(DbContext db)
{
    public async Task<Resolved<string>> ResolveAsync(
        WhisparrEntityKind kind, int coveId, MetadataSource source, CancellationToken ct)
        => (await ResolveEachAsync(kind, [coveId], source, ct).ConfigureAwait(false))[coveId];

    public async Task<IReadOnlyDictionary<int, Resolved<string>>> ResolveEachAsync(
        WhisparrEntityKind kind, IReadOnlyList<int> coveIds, MetadataSource source, CancellationToken ct)
        => await NamedAsync(CarriedBy(kind, coveIds), coveIds, source, ct).ConfigureAwait(false);

    public async Task<Resolved<string>> ResolveSceneAsync(int coveId, MetadataSource source, CancellationToken ct)
        => (await NamedAsync(CarriedByScenes([coveId]), [coveId], source, ct).ConfigureAwait(false))[coveId];

    /// <summary>In the order given. A scene with no single identifier is left out.</summary>
    public async Task<IReadOnlyList<(int CoveId, string RemoteId)>> ResolveScenesAsync(
        IReadOnlyList<int> coveIds, MetadataSource source, CancellationToken ct)
    {
        var named = await NamedAsync(CarriedByScenes(coveIds), coveIds, source, ct).ConfigureAwait(false);

        List<(int CoveId, string RemoteId)> identified = [];
        foreach (var coveId in coveIds.Distinct())
        {
            if (named[coveId].Value is { } remoteId)
            {
                identified.Add((coveId, remoteId));
            }
        }

        return identified;
    }

    private static async Task<IReadOnlyDictionary<int, Resolved<string>>> NamedAsync(
        IQueryable<CarriedIdentity> rows, IReadOnlyList<int> coveIds, MetadataSource source, CancellationToken ct)
    {
        var namespaced = IdentityEndpoint.StandardFor(source);
        var carried = await rows.ToListAsync(ct).ConfigureAwait(false);

        // Cove's endpoint rule cannot be translated into a query, so it is applied in memory.
        var named = carried
            .Where(row => IdentityEndpoint.Offers(row.Endpoint, row.RemoteId, namespaced))
            .ToLookup(row => row.CoveId, row => row.RemoteId);

        return coveIds.Distinct().ToDictionary(coveId => coveId, coveId => ResolutionOf(named[coveId]));
    }

    // Distinct values, because two spellings of one source can carry the same identifier.
    private static Resolved<string> ResolutionOf(IEnumerable<string> remoteIds)
        => remoteIds.Distinct(StringComparer.Ordinal).ToList() switch
        {
            [] => RefusalKind.NoIdentityInThisNamespace,
            [var only] => only,

            // Taking one would name whichever entity's row was read first.
            _ => RefusalKind.SeveralIdentitiesInThisNamespace,
        };

    private IQueryable<CarriedIdentity> CarriedBy(WhisparrEntityKind kind, IReadOnlyList<int> coveIds)
        => kind switch
        {
            WhisparrEntityKind.Studio => db.Set<StudioRemoteId>()
                .Where(row => coveIds.Contains(row.StudioId))
                .Select(row => new CarriedIdentity(row.StudioId, row.Endpoint, row.RemoteId)),
            WhisparrEntityKind.Performer => db.Set<PerformerRemoteId>()
                .Where(row => coveIds.Contains(row.PerformerId))
                .Select(row => new CarriedIdentity(row.PerformerId, row.Endpoint, row.RemoteId)),
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind), kind, "This is not an entity kind this product expresses."),
        };

    // Not a member of WhisparrEntityKind: the studio and performer routes read the kind from the
    // address, so one for scenes would open every one of them to a scene.
    private IQueryable<CarriedIdentity> CarriedByScenes(IReadOnlyList<int> coveIds)
        => db.Set<VideoRemoteId>()
            .Where(row => coveIds.Contains(row.VideoId))
            .Select(row => new CarriedIdentity(row.VideoId, row.Endpoint, row.RemoteId));

    private sealed record CarriedIdentity(int CoveId, string Endpoint, string RemoteId);
}
