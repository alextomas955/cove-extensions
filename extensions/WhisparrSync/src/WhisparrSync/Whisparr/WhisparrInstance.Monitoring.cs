using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// What this instance is asked to want, and what it answers about an entity it already holds.
internal sealed partial class WhisparrInstance
{
    /// <summary>Reads the <paramref name="kind"/> entity <paramref name="foreignId"/> names.</summary>
    /// <remarks>
    /// Returns whatever the instance answered, a not-found included: whether the entity is held at
    /// all is the caller's to classify. The foreign id arrives already resolved from a stored
    /// identity row.
    /// </remarks>
    public Task<WhisparrResponse> ReadEntityAsync(
        WhisparrEntityKind kind, string foreignId, CancellationToken ct)
        => kind switch
        {
            WhisparrEntityKind.Studio => GeneratedReadAsync(
                api => api.Api<WhisparrApi.IStudioApi>().GetStudioByIdAsync(Named(foreignId), ct)),
            WhisparrEntityKind.Performer => GeneratedReadAsync(
                api => api.Api<WhisparrApi.IPerformerApi>().GetPerformerByIdAsync(Named(foreignId), ct)),
            _ => throw NoRouteFor(kind),
        };

    /// <summary>
    /// Adds the <paramref name="kind"/> entity <paramref name="foreignId"/> names, monitored at
    /// <paramref name="scope"/>.
    /// </summary>
    /// <remarks>
    /// The scope applies to a studio only. This product sets no date gate on a performer, so a
    /// monitored performer covers the whole catalogue.
    /// <para>
    /// Sent once and never re-issued: a second attempt after an answer that did not arrive would act
    /// twice. Every flag that suppresses acquisition is composed here rather than passed in, so no
    /// caller can leave one out.
    /// </para>
    /// </remarks>
    public Task<WhisparrResponse> AddMonitoredEntityAsync(
        WhisparrEntityKind kind,
        string foreignId,
        MonitorScope scope,
        AddDefaults defaults,
        CancellationToken ct)
        => kind switch
        {
            WhisparrEntityKind.Studio => GeneratedSendAsync(
                api => api.Api<WhisparrApi.IStudioApi>().PostStudioAsync(
                    WhisparrBodyProjector.AddStudio(foreignId, scope, defaults, DateTimeOffset.UtcNow), ct)),
            WhisparrEntityKind.Performer => GeneratedSendAsync(
                api => api.Api<WhisparrApi.IPerformerApi>().PostPerformerAsync(
                    WhisparrBodyProjector.AddPerformer(foreignId, defaults), ct)),
            _ => throw NoRouteFor(kind),
        };

    /// <summary>
    /// Sets the monitored flag on the <paramref name="kind"/> entity the instance numbers
    /// <paramref name="entityId"/>.
    /// </summary>
    /// <remarks>
    /// Setting it true also sets whisparrMonitorNewItems true, so the instance wants what its
    /// catalogue sync brings in, and searchOnAdd false, so it searches for none of it. Every other
    /// field the instance holds for that entity is left unset, and an unset field is not applied.
    /// Setting the flag false governs what a later catalogue addition does and retracts nothing
    /// already wanted.
    /// </remarks>
    public Task<WhisparrResponse> SetEntityMonitoredAsync(
        WhisparrEntityKind kind, int entityId, bool monitored, CancellationToken ct)
        => kind switch
        {
            WhisparrEntityKind.Studio => GeneratedSendAsync(
                api => api.Api<WhisparrApi.IStudioEditorApi>().PutStudioEditorAsync(
                    WhisparrBodyProjector.SetStudioMonitored(entityId, monitored), ct)),
            WhisparrEntityKind.Performer => GeneratedSendAsync(
                api => api.Api<WhisparrApi.IPerformerEditorApi>().PutPerformerEditorAsync(
                    WhisparrBodyProjector.SetPerformerMonitored(entityId, monitored), ct)),
            _ => throw NoRouteFor(kind),
        };

    /// <summary>Sets only the monitored flag on the scene <paramref name="sceneId"/> names.</summary>
    /// <remarks>
    /// Every other field the instance holds for that scene is left unset, and an unset field is not
    /// applied. Setting the flag false retracts nothing already downloaded.
    /// <paramref name="sceneId"/> is the instance's own identifier for the scene, read off its row
    /// rather than taken from a browser.
    /// </remarks>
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

    /// <summary>Monitors the studio <paramref name="entityId"/> names at <paramref name="scope"/>.</summary>
    /// <remarks>
    /// One write, never <see cref="SetStudioScopeAsync"/> followed by
    /// <see cref="SetEntityMonitoredAsync"/>: the instance can undo the second of two writes to the
    /// same studio sent in a row, and answers both as accepted.
    /// </remarks>
    public Task<WhisparrResponse> MonitorStudioAtAsync(
        int entityId, MonitorScope scope, CancellationToken ct)
        => GeneratedSendAsync(
            api => api.Api<WhisparrApi.IStudioEditorApi>().PutStudioEditorAsync(
                WhisparrBodyProjector.MonitorStudioAt(entityId, scope, DateTimeOffset.UtcNow), ct));

    /// <summary>Sets the monitor scope on the studio <paramref name="entityId"/> names.</summary>
    /// <remarks>
    /// The scope gates only what a later catalogue read adds. It does not mark or unmark a scene the
    /// instance already holds, in either direction.
    /// </remarks>
    public Task<WhisparrResponse> SetStudioScopeAsync(
        int entityId, MonitorScope scope, CancellationToken ct)
        => GeneratedSendAsync(
            api => api.Api<WhisparrApi.IStudioEditorApi>().PutStudioEditorAsync(
                WhisparrBodyProjector.WithScope(entityId, scope, DateTimeOffset.UtcNow), ct));
}
