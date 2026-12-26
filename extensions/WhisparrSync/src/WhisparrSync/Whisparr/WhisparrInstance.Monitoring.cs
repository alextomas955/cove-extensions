using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// What this instance is asked to want, and what it answers about an entity it already holds.
internal sealed partial class WhisparrInstance
{
    public Task<WhisparrResponse> ReadEntityAsync(
        WhisparrEntityKind kind, string foreignId, CancellationToken ct)
        => kind == WhisparrEntityKind.Studio
            ? GeneratedReadAsync(
                api => api.Api<WhisparrApi.IStudioApi>().GetStudioByIdAsync(Named(foreignId), ct))
            : GeneratedReadAsync(
                api => api.Api<WhisparrApi.IPerformerApi>().GetPerformerByIdAsync(Named(foreignId), ct));

    public Task<WhisparrResponse> AddMonitoredEntityAsync(
        WhisparrEntityKind kind,
        string foreignId,
        MonitorScope scope,
        AddDefaults defaults,
        CancellationToken ct)
        => kind == WhisparrEntityKind.Studio
            ? GeneratedSendAsync(
                api => api.Api<WhisparrApi.IStudioApi>().PostStudioAsync(
                    WhisparrBodyProjector.AddStudio(foreignId, scope, defaults, DateTimeOffset.UtcNow), ct))
            : GeneratedSendAsync(
                api => api.Api<WhisparrApi.IPerformerApi>().PostPerformerAsync(
                    WhisparrBodyProjector.AddPerformer(foreignId, defaults), ct));

    public Task<WhisparrResponse> SetEntityMonitoredAsync(
        WhisparrEntityKind kind, int entityId, bool monitored, CancellationToken ct)
        => kind == WhisparrEntityKind.Studio
            ? GeneratedSendAsync(
                api => api.Api<WhisparrApi.IStudioEditorApi>().PutStudioEditorAsync(
                    WhisparrBodyProjector.SetStudioMonitored(entityId, monitored), ct))
            : GeneratedSendAsync(
                api => api.Api<WhisparrApi.IPerformerEditorApi>().PutPerformerEditorAsync(
                    WhisparrBodyProjector.SetPerformerMonitored(entityId, monitored), ct));

    // A field-scoped patch carrying only what changes: a whole-resource replace would write back a
    // resource read a moment earlier, dropping whatever the read did not answer with.
    public Task<WhisparrResponse> SetSceneMonitoredAsync(
        int sceneId, bool monitored, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sceneId, 1);

        return GeneratedSendAsync(
            api => api.Api<WhisparrApi.IMovieApi>().PatchMovieByIdAsync(
                sceneId, WhisparrBodyProjector.SceneMonitorPatch(monitored), ct));
    }

    public Task<WhisparrResponse> MonitorStudioAtAsync(
        int entityId, MonitorScope scope, CancellationToken ct)
        => GeneratedSendAsync(
            api => api.Api<WhisparrApi.IStudioEditorApi>().PutStudioEditorAsync(
                WhisparrBodyProjector.MonitorStudioAt(entityId, scope, DateTimeOffset.UtcNow), ct));

    public Task<WhisparrResponse> SetStudioScopeAsync(
        int entityId, MonitorScope scope, CancellationToken ct)
        => GeneratedSendAsync(
            api => api.Api<WhisparrApi.IStudioEditorApi>().PutStudioEditorAsync(
                WhisparrBodyProjector.WithScope(entityId, scope, DateTimeOffset.UtcNow), ct));
}
