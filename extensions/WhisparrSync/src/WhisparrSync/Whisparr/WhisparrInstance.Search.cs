using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Whisparr;

// The only members that can make Whisparr choose a release and download it.
internal sealed partial class WhisparrInstance
{
    /// <summary>
    /// Searches the monitored scenes of each entity. Every id must be one Whisparr holds, because
    /// it fails the whole command on the first it does not.
    /// </summary>
    public async Task<WhisparrAnswer> SearchMonitoredAsync(
        WhisparrEntityKind kind, IReadOnlyList<int> entityIds, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfZero(entityIds.Count);
        WhisparrSyncLog.SearchIssued(log, kind);

        return await GeneratedCommandAsync(WhisparrBodyProjector.SearchAllMonitored(kind, entityIds), ct)
            .ConfigureAwait(false);
    }

    /// <summary>Each identifier is Whisparr's own scene id, not the provider's.</summary>
    public async Task<WhisparrAnswer> SearchScenesAsync(IReadOnlyList<int> sceneIds, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfZero(sceneIds.Count);
        WhisparrSyncLog.SceneSearchIssued(log);

        return await GeneratedCommandAsync(WhisparrBodyProjector.SearchScenes(sceneIds), ct)
            .ConfigureAwait(false);
    }
}
