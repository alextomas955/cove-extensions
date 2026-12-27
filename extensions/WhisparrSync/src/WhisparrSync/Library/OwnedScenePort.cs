using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Identity;

namespace WhisparrSync.Library;

/// <summary>Which scenes of a catalogue the library holds.</summary>
// Binds the base DbContext rather than the host's own context type: this extension compiles against
// the host's entity assembly but not against the assembly that type lives in, and the host
// registers its context resolvable as the base type.
//
// The query is narrowed on the caller's identifiers, so its cost does not grow with what the library
// holds. There is no row cap: a cap truncates with no error.
internal sealed class OwnedScenePort(DbContext db)
{
    /// <summary>
    /// Which of <paramref name="providerSceneIds"/> the library holds under
    /// <paramref name="identityEndpoint"/>.
    /// </summary>
    /// <remarks>
    /// One query with a parameter for each identifier, so the caller bounds how many it passes.
    /// <para>
    /// Judged on the connected provider's endpoint alone. A scene the library holds under the other
    /// provider's identifier reads as missing, and there is no bridge between the two.
    /// </para>
    /// </remarks>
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

        // The endpoint rule is the host's, which no provider can translate, so it is applied in
        // memory. Comparing the two spellings as strings would answer that a scene the host itself
        // treats as identified is not held.
        return carried
            .Where(row => EndpointMatchGuard.SameSource(row.Endpoint, identityEndpoint))
            .Select(row => row.RemoteId)
            .ToHashSet(StringComparer.Ordinal);
    }
}
