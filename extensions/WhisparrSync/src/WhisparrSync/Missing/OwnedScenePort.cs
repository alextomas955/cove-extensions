using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Monitoring;

namespace WhisparrSync.Missing;

/// <summary>How many of an entity's videos carry no identifier from one source, out of how many.</summary>
public sealed record VideosWithoutSourceId(int Count, int Total);

/// <summary>What the library holds of the scenes one entity's catalogue lists.</summary>
public interface IOwnedScenePort
{
    /// <summary>
    /// Which of <paramref name="providerSceneIds"/> the library holds under
    /// <paramref name="identityEndpoint"/>.
    /// </summary>
    /// <remarks>
    /// Bounded by the page: one query whose parameters are the page's own identifiers, whatever the
    /// library's size.
    /// <para>
    /// Judged on the connected provider's endpoint alone. A scene the library holds under the other
    /// provider's identifier reads as missing, and there is no bridge between the two.
    /// </para>
    /// </remarks>
    Task<IReadOnlySet<string>> ReadOwnedAsync(
        string identityEndpoint, IReadOnlyList<string> providerSceneIds, CancellationToken ct);

    /// <summary>
    /// How many of the entity's videos carry no identifier from <paramref name="identityEndpoint"/>,
    /// so none of them can be matched to a scene.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is neither a studio nor a performer.
    /// </exception>
    Task<VideosWithoutSourceId> CountWithoutSourceIdAsync(
        WhisparrEntityKind kind, int coveId, string identityEndpoint, CancellationToken ct);
}

// Binds the base DbContext rather than the host's own context type: this extension compiles against
// the host's entity assembly but not against the assembly that type lives in, and the host
// registers its context resolvable as the base type.
//
// The query is narrowed on the page's own identifiers, so what one page costs does not grow with
// what the library holds. There is no row cap: a cap truncates with no error.
internal sealed class OwnedScenePort(DbContext db) : IOwnedScenePort
{
    public async Task<IReadOnlySet<string>> ReadOwnedAsync(
        string identityEndpoint, IReadOnlyList<string> providerSceneIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(providerSceneIds);

        if (providerSceneIds.Count == 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var pageIds = providerSceneIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (pageIds.Length == 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var carried = await db.Set<VideoRemoteId>()
            .AsNoTracking()
            .Where(row => pageIds.Contains(row.RemoteId))
            .Select(row => new { row.Endpoint, row.RemoteId })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // The endpoint rule is the host's, which no provider can translate, so it is applied in
        // memory. Comparing the two spellings as strings would answer that a scene the host itself
        // treats as identified is not held.
        return carried
            .Where(row => EndpointMatchGuard.SameSource(row.Endpoint, identityEndpoint))
            .Select(row => row.RemoteId)
            .ToHashSet(StringComparer.Ordinal);
    }

    public async Task<VideosWithoutSourceId> CountWithoutSourceIdAsync(
        WhisparrEntityKind kind, int coveId, string identityEndpoint, CancellationToken ct)
    {
        var videos = EntityFolderPort.VideoIdsOf(db, kind, coveId);
        var identities = db.Set<VideoRemoteId>().Where(row => videos.Contains(row.VideoId));

        // Read first because the host's endpoint rule cannot be translated. The rows are as many as
        // the endpoint spellings in use, whatever the entity's size.
        var spellings = await identities
            .Select(row => row.Endpoint)
            .Distinct()
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var ofThisSource = spellings
            .Where(spelling => EndpointMatchGuard.SameSource(spelling, identityEndpoint))
            .ToArray();

        var total = await videos.CountAsync(ct).ConfigureAwait(false);
        var carrying = await identities
            .Where(row => ofThisSource.Contains(row.Endpoint))
            .Select(row => row.VideoId)
            .Distinct()
            .CountAsync(ct)
            .ConfigureAwait(false);

        return new VideosWithoutSourceId(total - carrying, total);
    }
}
