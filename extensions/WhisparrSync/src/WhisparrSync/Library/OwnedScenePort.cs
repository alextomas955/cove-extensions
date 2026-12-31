using Microsoft.EntityFrameworkCore;
using WhisparrSync.Deleting;
using WhisparrSync.Identity;
using WhisparrSync.Paths;

namespace WhisparrSync.Library;

internal sealed class OwnedScenePort(DownloadedMoviePort movies)
{
    /// <summary>
    /// Which of <paramref name="providerSceneIds"/> the library holds under
    /// <paramref name="identityEndpoint"/> alone. A scene held under the other source's identifier
    /// reads as missing.
    /// </summary>
    /// <remarks>The query has a parameter for each identifier, so the caller bounds how many it
    /// passes.</remarks>
    public async Task<IReadOnlySet<string>> ReadOwnedAsync(
        string identityEndpoint, IReadOnlyList<string> providerSceneIds, CancellationToken ct)
        => (await ReadOwnersAsync(identityEndpoint, providerSceneIds, ct).ConfigureAwait(false))
            .Select(scene => scene.Key)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>As <see cref="ReadOwnedAsync"/>, with the videos that have each scene.</summary>
    public async Task<ILookup<string, int>> ReadOwnersAsync(
        string identityEndpoint, IReadOnlyList<string> providerSceneIds, CancellationToken ct)
    {
        var sceneIds = providerSceneIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (sceneIds.Length == 0)
        {
            return Enumerable.Empty<string>().ToLookup(id => id, _ => 0);
        }

        var carried = await movies.SceneIdentities
            .Where(row => sceneIds.Contains(row.RemoteId))
            .Select(row => new { row.Endpoint, row.RemoteId, row.VideoId })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // Cove's endpoint rule cannot be translated into a query, so it is applied in memory.
        return carried
            .Where(row => EndpointMatchGuard.SameSource(row.Endpoint, identityEndpoint))
            .Select(row => (row.RemoteId, row.VideoId))
            .Distinct()
            .ToLookup(row => row.RemoteId, row => row.VideoId, StringComparer.Ordinal);
    }

    /// <summary>
    /// The videos that have the scene, in any letter case. Cove stores an ID as somebody typed it.
    /// </summary>
    public async Task<int[]> ReadVideosOfAsync(string identityEndpoint, string providerSceneId, CancellationToken ct)
    {
        var carried = await movies.SceneIdentities
            .Where(row => StoredPath.Upper(row.RemoteId) == StoredPath.Upper(providerSceneId))
            .Select(row => new { row.Endpoint, row.VideoId })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return
        [
            .. carried
                .Where(row => EndpointMatchGuard.SameSource(row.Endpoint, identityEndpoint))
                .Select(row => row.VideoId)
                .Distinct(),
        ];
    }
}
