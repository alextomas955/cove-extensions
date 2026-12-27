using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// What this instance is asked to hold, to list and to want, and what it answers about an entity it holds.
internal sealed partial class WhisparrInstance
{
    /// <summary>Reads the <paramref name="kind"/> entity <paramref name="foreignId"/> names.</summary>
    /// <remarks>
    /// Returns whatever the instance answered, a not-found included: whether the entity is held at
    /// all is the caller's to classify. The foreign id arrives already resolved from a stored
    /// identity row.
    /// </remarks>
    public async Task<WhisparrAnswer<EntityOnInstance>> ReadEntityAsync(
        WhisparrEntityKind kind, string foreignId, CancellationToken ct)
    {
        var answered = await (kind switch
        {
            WhisparrEntityKind.Studio => GeneratedReadAsync(
                (WhisparrApi.StudioApi api) => api.GetStudioByIdAsync(Named(foreignId), ct), ct),
            WhisparrEntityKind.Performer => GeneratedReadAsync(
                (WhisparrApi.PerformerApi api) => api.GetPerformerByIdAsync(Named(foreignId), ct), ct),
            _ => throw NoRouteFor(kind),
        }).ConfigureAwait(false);
        return answered.Read(body => EntityOnInstance.In(kind, body));
    }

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
    public async Task<WhisparrAnswer<int?>> AddMonitoredEntityAsync(
        WhisparrEntityKind kind,
        string foreignId,
        MonitorScope scope,
        AddDefaults defaults,
        CancellationToken ct)
        => (await (kind switch
        {
            WhisparrEntityKind.Studio => GeneratedSendAsync(
                (WhisparrApi.StudioApi api) => api.PostStudioAsync(
                    WhisparrBodyProjector.AddStudio(foreignId, scope, defaults, clock.GetUtcNow()), ct), ct),
            WhisparrEntityKind.Performer => GeneratedSendAsync(
                (WhisparrApi.PerformerApi api) => api.PostPerformerAsync(
                    WhisparrBodyProjector.AddPerformer(foreignId, tracksOnly: false, defaults), ct), ct),
            _ => throw NoRouteFor(kind),
        }).ConfigureAwait(false)).Read(EntityIdIn);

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
    public async Task<WhisparrAnswer> SetEntityMonitoredAsync(
        WhisparrEntityKind kind, int entityId, bool monitored, CancellationToken ct)
        => await (kind switch
        {
            WhisparrEntityKind.Studio => GeneratedSendAsync(
                (WhisparrApi.StudioEditorApi api) => api.PutStudioEditorAsync(
                    WhisparrBodyProjector.SetStudioMonitored(entityId, monitored), ct), ct),
            WhisparrEntityKind.Performer => GeneratedSendAsync(
                (WhisparrApi.PerformerEditorApi api) => api.PutPerformerEditorAsync(
                    WhisparrBodyProjector.SetPerformerMonitored(entityId, monitored), ct), ct),
            _ => throw NoRouteFor(kind),
        }).ConfigureAwait(false);

    /// <summary>Sets only the monitored flag on the scene <paramref name="sceneId"/> names.</summary>
    /// <remarks>
    /// Every other field the instance holds for that scene is left unset, and an unset field is not
    /// applied. Setting the flag false retracts nothing already downloaded.
    /// <paramref name="sceneId"/> is the instance's own identifier for the scene, read off its row
    /// rather than taken from a browser.
    /// </remarks>
    // A field-scoped patch carrying only what changes: a whole-resource replace would write back a
    // resource read a moment earlier, dropping whatever the read did not answer with.
    public async Task<WhisparrAnswer> SetSceneMonitoredAsync(
        int sceneId, bool monitored, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sceneId, 1);

        return await GeneratedSendAsync(
            (WhisparrApi.MovieApi api) => api.PatchMovieByIdAsync(
                sceneId, WhisparrBodyProjector.SceneMonitorPatch(monitored), ct),
            ct).ConfigureAwait(false);
    }

    /// <summary>Monitors the studio <paramref name="entityId"/> names at <paramref name="scope"/>.</summary>
    /// <remarks>
    /// One write, never <see cref="SetStudioScopeAsync"/> followed by
    /// <see cref="SetEntityMonitoredAsync"/>: the instance can undo the second of two writes to the
    /// same studio sent in a row, and answers both as accepted.
    /// </remarks>
    public async Task<WhisparrAnswer> MonitorStudioAtAsync(
        int entityId, MonitorScope scope, CancellationToken ct)
        => await GeneratedSendAsync(
            (WhisparrApi.StudioEditorApi api) => api.PutStudioEditorAsync(
                WhisparrBodyProjector.MonitorStudioAt(entityId, scope, clock.GetUtcNow()), ct), ct)
            .ConfigureAwait(false);

    /// <summary>Sets the monitor scope on the studio <paramref name="entityId"/> names.</summary>
    /// <remarks>
    /// The scope gates only what a later catalogue read adds. It does not mark or unmark a scene the
    /// instance already holds, in either direction.
    /// </remarks>
    public async Task<WhisparrAnswer> SetStudioScopeAsync(
        int entityId, MonitorScope scope, CancellationToken ct)
        => await GeneratedSendAsync(
            (WhisparrApi.StudioEditorApi api) => api.PutStudioEditorAsync(
                WhisparrBodyProjector.WithScope(entityId, scope, clock.GetUtcNow()), ct), ct)
            .ConfigureAwait(false);

    /// <summary>
    /// Adds the <paramref name="kind"/> entity <paramref name="foreignId"/> names, so its catalogue
    /// is tracked and wanted by nothing.
    /// </summary>
    /// <remarks>
    /// The surface that reads what a reader is missing needs the instance to list the entity's scenes,
    /// and an instance lists none for an entity it has never been told about. This add is what makes
    /// that list exist without asking for a single download.
    /// <para>
    /// Distinct from monitoring the entity, which is a request for its scenes. Nothing added this way is
    /// wanted, nothing is searched, and a reader monitors what they choose afterwards, one scene or a
    /// selection at a time.
    /// </para>
    /// </remarks>
    public async Task<WhisparrAnswer<int?>> TrackCatalogueAsync(
        WhisparrEntityKind kind, string foreignId, AddDefaults defaults, CancellationToken ct)
        => (await (kind switch
        {
            WhisparrEntityKind.Studio => GeneratedSendAsync(
                (WhisparrApi.StudioApi api) => api.PostStudioAsync(
                    WhisparrBodyProjector.AddStudio(foreignId, scope: null, defaults, clock.GetUtcNow()), ct), ct, about: TrackingAdd),
            WhisparrEntityKind.Performer => GeneratedSendAsync(
                (WhisparrApi.PerformerApi api) => api.PostPerformerAsync(
                    WhisparrBodyProjector.AddPerformer(foreignId, tracksOnly: true, defaults), ct), ct, about: TrackingAdd),
            _ => throw NoRouteFor(kind),
        }).ConfigureAwait(false)).Read(EntityIdIn);

    /// <summary>
    /// Turns the <paramref name="kind"/> entity <paramref name="entityId"/> names, which the instance
    /// already holds, into one whose catalogue is tracked and wanted by nothing.
    /// </summary>
    /// <remarks>
    /// The instance creates a studio by itself when one of its scenes is added, and reads in no other
    /// scene of it. A studio's date gate is cleared, so its older scenes are tracked too. The profile,
    /// root folder and tags are left alone, and the catalogue is read on the next refresh rather than
    /// by this write.
    /// </remarks>
    public async Task<WhisparrAnswer> TrackHeldEntityAsync(
        WhisparrEntityKind kind, int entityId, CancellationToken ct)
        => await (kind switch
        {
            WhisparrEntityKind.Studio => GeneratedSendAsync(
                (WhisparrApi.StudioEditorApi api) => api.PutStudioEditorAsync(
                    WhisparrBodyProjector.TrackHeldStudio(entityId), ct), ct, about: TrackingAdd),
            WhisparrEntityKind.Performer => GeneratedSendAsync(
                (WhisparrApi.PerformerEditorApi api) => api.PutPerformerEditorAsync(
                    WhisparrBodyProjector.TrackHeldPerformer(entityId), ct), ct, about: TrackingAdd),
            _ => throw NoRouteFor(kind),
        }).ConfigureAwait(false);

    /// <summary>Makes each performer <paramref name="performerIds"/> names visible on the instance's lists.</summary>
    /// <remarks>
    /// One editor write that carries the ids and the visibility and nothing else, so each performer
    /// keeps its monitored flag, profile, folder and tags. An unmonitored performer stays
    /// unmonitored, so the instance wants none of its scenes. Each id is the instance's own, read off
    /// its row. Sent once, like every acting request.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="performerIds"/> is empty.</exception>
    // Sent under the library budget: the instance recounts each performer's scenes before it answers.
    public async Task<WhisparrAnswer> ListPerformersAsync(IReadOnlyList<int> performerIds, CancellationToken ct)
        => await GeneratedSendAsync(
            (WhisparrApi.PerformerEditorApi api) => api.PutPerformerEditorAsync(
                WhisparrBodyProjector.ListPerformers(performerIds), ct),
            ct,
            WhisparrTransport.LibraryReadTimeout).ConfigureAwait(false);

    /// <summary>Asks the instance to read each performer <paramref name="performerIds"/> names from its metadata source.</summary>
    /// <remarks>
    /// Fetches the photo and details. The instance reads no scene list for a performer it does not
    /// monitor, and the command searches for nothing. One command carries every id.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="performerIds"/> is empty.</exception>
    public async Task<WhisparrAnswer> RefreshPerformersAsync(IReadOnlyList<int> performerIds, CancellationToken ct)
        => await GeneratedCommandAsync(WhisparrBodyProjector.RefreshPerformers(performerIds), ct)
            .ConfigureAwait(false);

    /// <summary>Adds the scene <paramref name="foreignId"/> names to the instance's catalogue.</summary>
    /// <remarks>
    /// Non-acquiring: the add composes its own suppression flags. Sent once and never re-issued.
    /// <paramref name="monitored"/> is false for a scene the library already holds.
    /// <paramref name="folder"/> is the folder this extension built for the scene, as the instance
    /// spells it, and is null for a scene that has none.
    /// </remarks>
    public async Task<AddedScene> AddSceneAsync(
        string foreignId, bool monitored, AddDefaults defaults, string? folder, CancellationToken ct)
    {
        var answered = await GeneratedSendAsync(
            (WhisparrApi.MovieApi api) => api.PostMovieAsync(
                WhisparrBodyProjector.AddScene(foreignId, monitored, defaults, folder), ct),
            ct).ConfigureAwait(false);
        return new AddedScene(
            answered.Outcome,
            answered.StatusCode,
            answered.Read(RegisteredScene.In).Value,
            AlreadyHeld: !answered.Taken && NamesASceneAlreadyHeld(answered.Value));
    }

    // Transcribed from what the instance answers an add for a scene it already holds.
    private const string AlreadyHeldErrorCode = "MovieExistsValidator";

    // Only the error code is read. The rest of the refusal document carries a full stack trace.
    private static bool NamesASceneAlreadyHeld(string? refusal)
        => WhisparrPayloadReader.ArrayIn(refusal) is { } failures
            && failures.OfType<JsonObject>().Any(
                failure => WhisparrPayloadReader.Text(failure, "errorCode") == AlreadyHeldErrorCode);

    // Null where the add named no entry. The instance took it all the same.
    private static int? EntityIdIn(string body)
        => WhisparrPayloadReader.ObjectIn(body) is { } entity ? WhisparrPayloadReader.PositiveId(entity) : null;

    /// <summary>Asks the instance to re-read the catalogue of the entity <paramref name="entityId"/> names.</summary>
    /// <remarks>
    /// Pulls whatever the instance's own metadata provider lists for that entity. Names a catalogue
    /// rather than a release, so nothing is searched. Sent once, like every acting request.
    /// </remarks>
    public async Task<WhisparrAnswer> RefreshCatalogueAsync(
        WhisparrEntityKind kind, int entityId, CancellationToken ct)
        => await GeneratedCommandAsync(WhisparrBodyProjector.RefreshCatalogue(kind, entityId), ct)
            .ConfigureAwait(false);
}
