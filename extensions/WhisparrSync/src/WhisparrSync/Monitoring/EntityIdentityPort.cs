using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Options;

namespace WhisparrSync.Monitoring;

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
internal sealed class EntityIdentityPort(DbContext db, OptionsStore options)
{
    /// <summary>
    /// What the <paramref name="kind"/> entity <paramref name="coveId"/> names is known as in
    /// <paramref name="source"/>'s namespace.
    /// </summary>
    /// <remarks>
    /// The two sources identify entities in namespaces neither shares, so a row in one is no
    /// identity in the other.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is not a kind this product expresses. A kind resolving to another
    /// kind's identity table would aim this extension's credential at an unrelated entity.
    /// </exception>
    public async Task<IdentityResolution> ResolveAsync(
        WhisparrEntityKind kind, int coveId, MetadataSource source, CancellationToken ct)
    {
        var rows = CarriedBy(kind, coveId);
        if (coveId < 1)
        {
            return IdentityResolution.Unmatched;
        }

        var namespaced = await IdentityEndpoint.NamespacedAsync(options, source, ct)
            .ConfigureAwait(false);

        var carried = await rows.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);

        // The endpoint rule is the host's and no provider can translate it into a query, so it is
        // applied in memory. Comparing the two spellings as strings would report an entity the host
        // treats as identified as carrying none. Distinct values rather than matching rows: two
        // spellings of one source carrying the same identifier are no ambiguity.
        var named = carried
            .Where(row => IdentityEndpoint.Offers(row.Endpoint, row.RemoteId, namespaced))
            .Select(row => row.RemoteId)
            .Distinct(StringComparer.Ordinal)
            .Take(2)
            .ToList();

        return named.Count switch
        {
            0 => IdentityResolution.Unmatched,
            1 => IdentityResolution.At(named[0]),
            _ => IdentityResolution.Ambiguous,
        };
    }

    // Each kind has its own identity table and indexed column; no table is reachable from another
    // kind's entity without a navigation walk.
    private IQueryable<CarriedIdentity> CarriedBy(WhisparrEntityKind kind, int coveId)
        => kind switch
        {
            WhisparrEntityKind.Studio => db.Set<StudioRemoteId>()
                .Where(row => row.StudioId == coveId)
                .Select(row => new CarriedIdentity(row.Endpoint, row.RemoteId)),
            WhisparrEntityKind.Performer => db.Set<PerformerRemoteId>()
                .Where(row => row.PerformerId == coveId)
                .Select(row => new CarriedIdentity(row.Endpoint, row.RemoteId)),
            WhisparrEntityKind.Tag => db.Set<TagRemoteId>()
                .Where(row => row.TagId == coveId)
                .Select(row => new CarriedIdentity(row.Endpoint, row.RemoteId)),
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind), kind, "This is not an entity kind this product expresses."),
        };

    private sealed record CarriedIdentity(string Endpoint, string RemoteId);
}
