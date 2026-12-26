using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

// The two members that can make this instance acquire anything.
internal sealed partial class WhisparrInstance
{
    /// <summary>Asks the instance to look for the monitored catalogue of entities it holds.</summary>
    /// <remarks>
    /// Makes the instance download. One command carries every id, so each entity is searched once.
    /// Every id must be one the instance holds: the instance fails the whole command on the first id
    /// it does not hold.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="entityIds"/> is empty.</exception>
    public async Task<WhisparrAnswer<int?>> SearchMonitoredAsync(
        WhisparrEntityKind kind, IReadOnlyList<int> entityIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entityIds);
        ArgumentOutOfRangeException.ThrowIfZero(entityIds.Count);
        WhisparrSyncLog.SearchIssued(log, kind);

        return (await GeneratedCommandAsync(WhisparrBodyProjector.SearchAllMonitored(kind, entityIds), ct)
                .ConfigureAwait(false))
            .Read(CommandIdIn);
    }

    /// <summary>Asks the instance to look for each scene <paramref name="sceneIds"/> names.</summary>
    /// <remarks>
    /// Makes the instance download. One command carries every id, so each scene is searched once.
    /// Each identifier is the instance's own scene id, not the provider's, and is read off the
    /// instance's row for the scene rather than taken from a browser.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sceneIds"/> is empty.</exception>
    // The log line takes no arguments: the scene, the instance and the key are caller-supplied or
    // credentials, and a log sink is durable and readable.
    public async Task<WhisparrAnswer<int?>> SearchScenesAsync(IReadOnlyList<int> sceneIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sceneIds);
        ArgumentOutOfRangeException.ThrowIfZero(sceneIds.Count);
        WhisparrSyncLog.SceneSearchIssued(log);

        return (await GeneratedCommandAsync(WhisparrBodyProjector.SearchScenes(sceneIds), ct)
                .ConfigureAwait(false))
            .Read(CommandIdIn);
    }
}
