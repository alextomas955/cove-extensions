using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Identity;

namespace WhisparrSync.Library;

internal sealed class OwnedScenePort(DbContext db)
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
    {
        if (providerSceneIds.Count == 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var sceneIds = providerSceneIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (sceneIds.Length == 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var carried = await db.Set<VideoRemoteId>()
            .AsNoTracking()
            .Where(row => sceneIds.Contains(row.RemoteId))
            .Select(row => new { row.Endpoint, row.RemoteId })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        // Cove's endpoint rule cannot be translated into a query, so it is applied in memory.
        return carried
            .Where(row => EndpointMatchGuard.SameSource(row.Endpoint, identityEndpoint))
            .Select(row => row.RemoteId)
            .ToHashSet(StringComparer.Ordinal);
    }
}
