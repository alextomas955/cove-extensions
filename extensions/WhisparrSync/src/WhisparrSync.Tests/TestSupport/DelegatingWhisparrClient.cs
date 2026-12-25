using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

// Forwards every member to the client it wraps, so a case can override the one member whose answer
// or timing it is about and leave the rest to the recorder.
internal abstract class DelegatingWhisparrClient(IWhisparrClient inner) : IWhisparrClient
{
    public virtual Task<WhisparrResponse> ReadNotificationSchemaAsync(CancellationToken ct)
        => inner.ReadNotificationSchemaAsync(ct);

    public virtual Task<WhisparrResponse> ListNotificationsAsync(CancellationToken ct)
        => inner.ListNotificationsAsync(ct);

    public virtual Task<WhisparrResponse> ReadRootFoldersAsync(CancellationToken ct)
        => inner.ReadRootFoldersAsync(ct);

    public virtual Task<WhisparrResponse> ReadMetadataSourceAsync(CancellationToken ct)
        => inner.ReadMetadataSourceAsync(ct);

    public virtual Task<WhisparrResponse> ReadQualityProfilesAsync(CancellationToken ct)
        => inner.ReadQualityProfilesAsync(ct);

    public virtual Task<WhisparrResponse> ReadHistoryAsync(int page, int pageSize, CancellationToken ct)
        => inner.ReadHistoryAsync(page, pageSize, ct);

    public virtual Task<WhisparrResponse> ReadCommandAsync(int commandId, CancellationToken ct)
        => inner.ReadCommandAsync(commandId, ct);

    public virtual Task<WhisparrResponse> CreateNotificationAsync(JsonNode body, CancellationToken ct)
        => inner.CreateNotificationAsync(body, ct);

    public virtual Task<WhisparrResponse> UpdateNotificationAsync(int id, JsonNode body, CancellationToken ct)
        => inner.UpdateNotificationAsync(id, body, ct);

    public virtual Task<WhisparrResponse> TestNotificationAsync(JsonNode body, CancellationToken ct)
        => inner.TestNotificationAsync(body, ct);

    public virtual Task<WhisparrResponse> ReadStudioAsync(string foreignId, CancellationToken ct)
        => inner.ReadStudioAsync(foreignId, ct);

    public virtual Task<WhisparrResponse> AddMonitoredStudioAsync(string foreignId, MonitorScope scope, AddDefaults defaults, CancellationToken ct)
        => inner.AddMonitoredStudioAsync(foreignId, scope, defaults, ct);

    public virtual Task<WhisparrResponse> SetStudioMonitoredAsync(int entityId, bool monitored, CancellationToken ct)
        => inner.SetStudioMonitoredAsync(entityId, monitored, ct);

    public virtual Task<WhisparrResponse> MonitorStudioAtAsync(int entityId, MonitorScope scope, CancellationToken ct)
        => inner.MonitorStudioAtAsync(entityId, scope, ct);

    public virtual Task<WhisparrResponse> SetStudioScopeAsync(int entityId, MonitorScope scope, CancellationToken ct)
        => inner.SetStudioScopeAsync(entityId, scope, ct);

    public virtual Task<WhisparrResponse> ReadPerformerAsync(string foreignId, CancellationToken ct)
        => inner.ReadPerformerAsync(foreignId, ct);

    public virtual Task<WhisparrResponse> AddMonitoredPerformerAsync(string foreignId, AddDefaults defaults, CancellationToken ct)
        => inner.AddMonitoredPerformerAsync(foreignId, defaults, ct);

    public virtual Task<WhisparrResponse> SetPerformerMonitoredAsync(int entityId, bool monitored, CancellationToken ct)
        => inner.SetPerformerMonitoredAsync(entityId, monitored, ct);

    public virtual Task<WhisparrResponse> AddSceneAsync(
        string foreignId, bool monitored, AddDefaults defaults, CancellationToken ct)
        => inner.AddSceneAsync(foreignId, monitored, defaults, ct);

    public virtual Task<WhisparrResponse> RefreshCatalogueAsync(WhisparrEntityKind kind, int entityId, CancellationToken ct)
        => inner.RefreshCatalogueAsync(kind, entityId, ct);

    public virtual Task<WhisparrResponse> MoveEntityFolderAsync(int entityId, string rootFolderPath, string? entityFolderPath, CancellationToken ct)
        => inner.MoveEntityFolderAsync(entityId, rootFolderPath, entityFolderPath, ct);

    public virtual Task<WhisparrResponse> ReadInstanceFolderAsync(string directory, CancellationToken ct)
        => inner.ReadInstanceFolderAsync(directory, ct);

    public virtual Task<WhisparrResponse> ReadFileAsync(OwnedFilePlacement file, CancellationToken ct)
        => inner.ReadFileAsync(file, ct);

    public virtual Task<WhisparrResponse> ReadRecordedFilesAsync(int entityId, CancellationToken ct)
        => inner.ReadRecordedFilesAsync(entityId, ct);

    public virtual Task<WhisparrResponse> ReadMediaManagementAsync(CancellationToken ct)
        => inner.ReadMediaManagementAsync(ct);

    public virtual Task<WhisparrResponse> ReadNamingSettingsAsync(CancellationToken ct)
        => inner.ReadNamingSettingsAsync(ct);

    public virtual Task<WhisparrResponse> SetRenamingAsync(
        RenamingFlags members, bool enabled, CancellationToken ct)
        => inner.SetRenamingAsync(members, enabled, ct);

    public virtual Task<WhisparrResponse> SetMediaManagementAsync(
        string member, bool enabled, CancellationToken ct)
        => inner.SetMediaManagementAsync(member, enabled, ct);

    public virtual Task<WhisparrResponse> ReadHostSettingsAsync(CancellationToken ct)
        => inner.ReadHostSettingsAsync(ct);

    public virtual Task<bool?> IsCatalogueReadPendingAsync(
        WhisparrEntityKind kind, int entityId, CancellationToken ct)
        => inner.IsCatalogueReadPendingAsync(kind, entityId, ct);

    public virtual Task<WhisparrResponse> AttachOwnedFilesAsync(JsonNode files, CancellationToken ct)
        => inner.AttachOwnedFilesAsync(files, ct);

    public virtual Task<WhisparrResponse> ReadSceneByRemoteIdAsync(string remoteId, CancellationToken ct)
        => inner.ReadSceneByRemoteIdAsync(remoteId, ct);

    public virtual Task<SceneExclusionReading> ReduceExclusionsAsync(IReadOnlyCollection<string> providerSceneIds, CancellationToken ct)
        => inner.ReduceExclusionsAsync(providerSceneIds, ct);

    public virtual Task<SceneExclusionLookup> FindSceneExclusionAsync(string foreignId, CancellationToken ct)
        => inner.FindSceneExclusionAsync(foreignId, ct);

    public virtual Task<WhisparrResponse> AddSceneExclusionAsync(
        string foreignId, string? title, CancellationToken ct)
        => inner.AddSceneExclusionAsync(foreignId, title, ct);

    public virtual Task<WhisparrResponse> TakeOverSceneExclusionAsync(
        int exclusionId, string foreignId, string? title, CancellationToken ct)
        => inner.TakeOverSceneExclusionAsync(exclusionId, foreignId, title, ct);

    public virtual Task<WhisparrResponse> RemoveSceneExclusionAsync(int exclusionId, CancellationToken ct)
        => inner.RemoveSceneExclusionAsync(exclusionId, ct);

    public virtual Task<IReadOnlyDictionary<string, WhisparrHeldCard>> ReadHeldEntitiesAsync(WhisparrEntityKind kind, IReadOnlyList<string> foreignIds, CancellationToken ct)
        => inner.ReadHeldEntitiesAsync(kind, foreignIds, ct);

    public virtual Task<IReadOnlyDictionary<string, WhisparrHeldCard>> ReadHeldSceneCardsAsync(IReadOnlyList<string> foreignIds, CancellationToken ct)
        => inner.ReadHeldSceneCardsAsync(foreignIds, ct);

    public virtual Task<IReadOnlyDictionary<int, SceneDownload>> ReadDownloadsAsync(IReadOnlyList<int> sceneIds, CancellationToken ct)
        => inner.ReadDownloadsAsync(sceneIds, ct);

    public virtual Task<WhisparrResponse> ReadHealthAsync(CancellationToken ct)
        => inner.ReadHealthAsync(ct);

    public virtual Task<WhisparrResponse> ReadQueueStatusAsync(CancellationToken ct)
        => inner.ReadQueueStatusAsync(ct);

    public virtual Task<WhisparrEntityCatalogue> ReadEntityCatalogueAsync(WhisparrEntityKind kind, string foreignId, CancellationToken ct)
        => inner.ReadEntityCatalogueAsync(kind, foreignId, ct);

    public virtual Task<WhisparrResponse> TrackStudioCatalogueAsync(string foreignId, AddDefaults defaults, CancellationToken ct)
        => inner.TrackStudioCatalogueAsync(foreignId, defaults, ct);

    public virtual Task<WhisparrResponse> TrackPerformerCatalogueAsync(string foreignId, AddDefaults defaults, CancellationToken ct)
        => inner.TrackPerformerCatalogueAsync(foreignId, defaults, ct);

    public virtual Task<WhisparrResponse> TrackHeldStudioAsync(int entityId, CancellationToken ct)
        => inner.TrackHeldStudioAsync(entityId, ct);

    public virtual Task<WhisparrResponse> TrackHeldPerformerAsync(int entityId, CancellationToken ct)
        => inner.TrackHeldPerformerAsync(entityId, ct);

    public virtual Task<WhisparrResponse> ListPerformersAsync(IReadOnlyList<int> performerIds, CancellationToken ct)
        => inner.ListPerformersAsync(performerIds, ct);

    public virtual Task<WhisparrResponse> RefreshPerformersAsync(IReadOnlyList<int> performerIds, CancellationToken ct)
        => inner.RefreshPerformersAsync(performerIds, ct);

    public virtual Task<WhisparrResponse> SetSceneMonitoredAsync(int sceneId, bool monitored, CancellationToken ct)
        => inner.SetSceneMonitoredAsync(sceneId, monitored, ct);

    public virtual Task<WhisparrResponse> SearchMonitoredAsync(WhisparrEntityKind kind, IReadOnlyList<int> entityIds, CancellationToken ct)
        => inner.SearchMonitoredAsync(kind, entityIds, ct);

    public virtual Task<WhisparrResponse> SearchScenesAsync(IReadOnlyList<int> sceneIds, CancellationToken ct)
        => inner.SearchScenesAsync(sceneIds, ct);
}
