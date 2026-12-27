using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Refusals;

namespace WhisparrSync.Identity;

/// <summary>
/// Reads the identifier an entity is known by in the connected instance's metadata namespace.
/// </summary>
/// <remarks>
/// The only source of an outbound identifier. No caller supplies one, so aiming this extension's
/// credential at an entity of the caller's choosing is not expressible.
/// </remarks>
// Binds the base DbContext because this extension compiles against the host's entity assembly but
// not against the assembly its context lives in, and the host registers that context resolvable as
// the base type.
//
// Every read is a query narrowed on the indexed identifier column, never a navigation walk: a
// filter applied after loading is linear in the library.
internal sealed class EntityIdentityPort(DbContext db)
{
    /// <summary>
    /// What the <paramref name="kind"/> entity <paramref name="coveId"/> names is known as in
    /// <paramref name="source"/>'s namespace.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is not a kind this product expresses. A kind resolving to another
    /// kind's identity table would aim this extension's credential at an unrelated entity.
    /// </exception>
    public async Task<Resolved<string>> ResolveAsync(
        WhisparrEntityKind kind, int coveId, MetadataSource source, CancellationToken ct)
        => (await ResolveEachAsync(kind, [coveId], source, ct).ConfigureAwait(false))[coveId];

    /// <summary>What each of <paramref name="coveIds"/> is known as, by its Cove id, from one query.</summary>
    /// <remarks>
    /// The two sources identify entities in namespaces neither shares, so a row in one is no
    /// identity in the other.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is not a kind this product expresses.
    /// </exception>
    public async Task<IReadOnlyDictionary<int, Resolved<string>>> ResolveEachAsync(
        WhisparrEntityKind kind, IReadOnlyList<int> coveIds, MetadataSource source, CancellationToken ct)
        => await NamedAsync(CarriedBy(kind, coveIds), coveIds, source, ct).ConfigureAwait(false);

    /// <summary>
    /// What the scene <paramref name="coveId"/> names is known as in <paramref name="source"/>'s
    /// namespace.
    /// </summary>
    public async Task<Resolved<string>> ResolveSceneAsync(int coveId, MetadataSource source, CancellationToken ct)
        => (await NamedAsync(CarriedByScenes([coveId]), [coveId], source, ct).ConfigureAwait(false))[coveId];

    /// <summary>
    /// The identifier each scene of <paramref name="coveIds"/> is known by, in the order they were
    /// given, from one query.
    /// </summary>
    /// <remarks>
    /// A scene with no single identifier is left out, so a caller has nothing to send for it.
    /// </remarks>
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

        // The endpoint rule is the host's and no provider can translate it into a query, so it is
        // applied in memory. Comparing the two spellings as strings would report an entity the host
        // treats as identified as carrying none.
        var named = carried
            .Where(row => IdentityEndpoint.Offers(row.Endpoint, row.RemoteId, namespaced))
            .ToLookup(row => row.CoveId, row => row.RemoteId);

        return coveIds.Distinct().ToDictionary(coveId => coveId, coveId => ResolutionOf(named[coveId]));
    }

    // Distinct values rather than matching rows: two spellings of one source carrying the same
    // identifier are no ambiguity.
    private static Resolved<string> ResolutionOf(IEnumerable<string> remoteIds)
        => remoteIds.Distinct(StringComparer.Ordinal).ToList() switch
        {
            [] => RefusalKind.NoIdentityInThisNamespace,
            [var only] => only,

            // Not one of them: which entity the request names would depend on which row was read first.
            _ => RefusalKind.SeveralIdentitiesInThisNamespace,
        };

    // Each kind has its own identity table and indexed column; no table is reachable from another
    // kind's entity without a navigation walk.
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

    // Not a kind of its own: the studio and performer routes read the kind from the address, so one for
    // scenes would open every one of them to a scene.
    private IQueryable<CarriedIdentity> CarriedByScenes(IReadOnlyList<int> coveIds)
        => db.Set<VideoRemoteId>()
            .Where(row => coveIds.Contains(row.VideoId))
            .Select(row => new CarriedIdentity(row.VideoId, row.Endpoint, row.RemoteId));

    private sealed record CarriedIdentity(int CoveId, string Endpoint, string RemoteId);
}
