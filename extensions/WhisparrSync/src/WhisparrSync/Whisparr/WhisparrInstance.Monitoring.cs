using System.Globalization;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

internal sealed partial class WhisparrInstance
{
    /// <summary>Returns whatever Whisparr answered, a not-found included.</summary>
    public async Task<WhisparrAnswer<EntityOnInstance>> ReadEntityAsync(
        WhisparrEntityKind kind, string foreignId, CancellationToken ct)
    {
        var answered = await (kind switch
        {
            WhisparrEntityKind.Studio => StudioAsync(foreignId, ct),
            WhisparrEntityKind.Performer => GeneratedReadAsync(
                (WhisparrApi.PerformerApi api) => api.GetPerformerByIdAsync(Named(foreignId), ct), ct),
            _ => throw NoRouteFor(kind),
        }).ConfigureAwait(false);
        return answered.Read(body => EntityOnInstance.In(body, kind));
    }

    private Task<WhisparrAnswer<string>> StudioAsync(string foreignId, CancellationToken ct)
        => GeneratedReadAsync(
            (WhisparrApi.StudioApi api) => api.GetStudioByIdAsync(Named(foreignId), ct), ct);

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
                    WhisparrBodyProjector.AddStudio(foreignId, scope, defaults, Clock.GetUtcNow()), ct), ct),
            WhisparrEntityKind.Performer => GeneratedSendAsync(
                (WhisparrApi.PerformerApi api) => api.PostPerformerAsync(
                    WhisparrBodyProjector.AddPerformer(foreignId, scope, defaults, Clock.GetUtcNow()), ct), ct),
            _ => throw NoRouteFor(kind),
        }).ConfigureAwait(false)).Read(EntityIdIn);

    /// <summary>
    /// Setting it true also makes Whisparr want new scenes and turns search-on-add off. Setting it
    /// false changes nothing already wanted. Every other field stays, the date gate included.
    /// </summary>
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

    /// <summary>
    /// <paramref name="sceneId"/> is Whisparr's own identifier. Setting the flag false takes back
    /// nothing already downloaded.
    /// </summary>
    // A patch carrying only the flag. Replacing the whole resource would drop whatever the read did
    // not answer with.
    public async Task<WhisparrAnswer<RegisteredScene>> SetSceneMonitoredAsync(
        int sceneId, bool monitored, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sceneId, 1);

        return (await GeneratedSendAsync(
            (WhisparrApi.MovieApi api) => api.PatchMovieByIdAsync(
                sceneId, WhisparrBodyProjector.SceneMonitorPatch(monitored), ct),
            ct).ConfigureAwait(false)).Read(RegisteredScene.In);
    }

    /// <summary>
    /// Whisparr gives the profile to each scene it adds for the entity from then on. The scenes it
    /// has keep theirs, and it searches for nothing.
    /// </summary>
    public async Task<WhisparrAnswer> SetEntityQualityProfileAsync(
        WhisparrEntityKind kind, int entityId, int qualityProfileId, CancellationToken ct)
        => await (kind switch
        {
            WhisparrEntityKind.Studio => GeneratedSendAsync(
                (WhisparrApi.StudioEditorApi api) => api.PutStudioEditorAsync(
                    WhisparrBodyProjector.SetStudioQualityProfile(entityId, qualityProfileId), ct), ct),
            WhisparrEntityKind.Performer => GeneratedSendAsync(
                (WhisparrApi.PerformerEditorApi api) => api.PutPerformerEditorAsync(
                    WhisparrBodyProjector.SetPerformerQualityProfile(entityId, qualityProfileId), ct), ct),
            _ => throw NoRouteFor(kind),
        }).ConfigureAwait(false);

    /// <summary>
    /// Whisparr searches for the name instead of the studio's own, and finds the studio of a release by
    /// either. A blank name removes the one it has. It searches for nothing now, and can refuse the
    /// write for another member of the studio, such as a root folder that is gone.
    /// </summary>
    // The editor route has no such member. This one replaces the whole studio, so it is read again just
    // before. The generated model is no body for it: Whisparr would reset a member the model lacks.
    public async Task<WhisparrAnswer> SetStudioSearchNameAsync(
        string foreignId, int studioId, string name, CancellationToken ct)
        => await ReplaceAsync(
            string.Create(CultureInfo.InvariantCulture, $"{StudioPath}/{studioId}"),
            await StudioAsync(foreignId, ct).ConfigureAwait(false),
            studio => WhisparrPayloadReader.PositiveId(studio) == studioId,
            studio => studio["searchTitle"] = name.Length == 0 ? null : name,
            ct,
            Entities).ConfigureAwait(false);

    /// <summary>
    /// <paramref name="sceneId"/> is Whisparr's own identifier. Whisparr judges the next release it
    /// finds by the profile, and searches for nothing.
    /// </summary>
    public async Task<WhisparrAnswer<RegisteredScene>> SetSceneQualityProfileAsync(
        int sceneId, int qualityProfileId, CancellationToken ct)
        => (await GeneratedSendAsync(
            (WhisparrApi.MovieEditorApi api) => api.PutMovieEditorAsync(
                WhisparrBodyProjector.SetSceneQualityProfile(sceneId, qualityProfileId), ct), ct)
            .ConfigureAwait(false)).Read(RegisteredScene.InListOfOne);

    /// <summary>
    /// The scope decides only what a later catalogue read adds. It marks or unmarks no scene
    /// Whisparr already holds. One write, because Whisparr can undo the second of two writes to one
    /// entity sent in a row, and answers both as accepted.
    /// </summary>
    public async Task<WhisparrAnswer> MonitorEntityAtAsync(
        WhisparrEntityKind kind, int entityId, MonitorScope scope, CancellationToken ct)
        => await (kind switch
        {
            WhisparrEntityKind.Studio => GeneratedSendAsync(
                (WhisparrApi.StudioEditorApi api) => api.PutStudioEditorAsync(
                    WhisparrBodyProjector.MonitorStudioAt(entityId, scope, Clock.GetUtcNow()), ct), ct),
            WhisparrEntityKind.Performer => GeneratedSendAsync(
                (WhisparrApi.PerformerEditorApi api) => api.PutPerformerEditorAsync(
                    WhisparrBodyProjector.MonitorPerformerAt(entityId, scope, Clock.GetUtcNow()), ct), ct),
            _ => throw NoRouteFor(kind),
        }).ConfigureAwait(false);

    /// <summary>
    /// Adds the entity so that Whisparr lists its scenes, without wanting or searching for any of
    /// them. Whisparr lists none for an entity it has never been told about.
    /// </summary>
    public async Task<WhisparrAnswer<int?>> TrackCatalogueAsync(
        WhisparrEntityKind kind, string foreignId, AddDefaults defaults, CancellationToken ct)
        => (await (kind switch
        {
            WhisparrEntityKind.Studio => GeneratedSendAsync(
                (WhisparrApi.StudioApi api) => api.PostStudioAsync(
                    WhisparrBodyProjector.AddStudio(foreignId, scope: null, defaults, Clock.GetUtcNow()), ct), ct, about: TrackingAdd),
            WhisparrEntityKind.Performer => GeneratedSendAsync(
                (WhisparrApi.PerformerApi api) => api.PostPerformerAsync(
                    WhisparrBodyProjector.AddPerformer(foreignId, scope: null, defaults, Clock.GetUtcNow()), ct), ct, about: TrackingAdd),
            _ => throw NoRouteFor(kind),
        }).ConfigureAwait(false)).Read(EntityIdIn);

    /// <summary>
    /// The same for an entity Whisparr already holds. Whisparr creates a studio by itself when one
    /// of its scenes is added, and reads in no other scene of it. The catalogue is read on the next
    /// refresh, not by this write.
    /// </summary>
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

    /// <summary>
    /// Makes each performer visible on Whisparr's lists. Each keeps its monitored flag, so Whisparr
    /// wants no scene of an unmonitored one. The ids are Whisparr's own.
    /// </summary>
    // Sent with the longer time limit, because Whisparr recounts each performer's scenes before it
    // answers.
    public async Task<WhisparrAnswer> ListPerformersAsync(IReadOnlyList<int> performerIds, CancellationToken ct)
        => await GeneratedSendAsync(
            (WhisparrApi.PerformerEditorApi api) => api.PutPerformerEditorAsync(
                WhisparrBodyProjector.ListPerformers(performerIds), ct),
            ct,
            WhisparrTransport.LibraryReadTimeout).ConfigureAwait(false);

    /// <summary>
    /// Fetches the photo and details. Whisparr reads no scene list for a performer it does not
    /// monitor, and the command searches for nothing.
    /// </summary>
    public async Task<WhisparrAnswer> RefreshPerformersAsync(IReadOnlyList<int> performerIds, CancellationToken ct)
        => await GeneratedCommandAsync(WhisparrBodyProjector.RefreshPerformers(performerIds), ct)
            .ConfigureAwait(false);

    /// <summary>
    /// The add searches for nothing. <paramref name="monitored"/> is false for a scene the library
    /// already holds. <paramref name="folder"/> is the folder this extension built for the scene,
    /// as Whisparr spells it, or null.
    /// </summary>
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
            AlreadyHeld: !answered.Taken && NamesASceneAlreadyHeld(answered.Value))
        {
            Refusal = answered.Taken ? null : RefusalText.In(answered.Value),
        };
    }

    // What Whisparr answers an add for a scene it already holds.
    private const string AlreadyHeldErrorCode = "MovieExistsValidator";

    // Only the error code decides. RefusalText reads the message, for the log.
    private static bool NamesASceneAlreadyHeld(string? refusal)
        => WhisparrPayloadReader.ArrayIn(refusal) is { } failures
            && failures.OfType<JsonObject>().Any(
                failure => WhisparrPayloadReader.Text(failure, "errorCode") == AlreadyHeldErrorCode);

    // Null where the add named no entry. Whisparr took it all the same.
    private static int? EntityIdIn(string body)
        => WhisparrPayloadReader.ObjectIn(body) is { } entity ? WhisparrPayloadReader.PositiveId(entity) : null;

    /// <summary>
    /// Reads whatever Whisparr's metadata source lists for the entity. Searches for nothing.
    /// </summary>
    public async Task<WhisparrAnswer> RefreshCatalogueAsync(
        WhisparrEntityKind kind, int entityId, CancellationToken ct)
        => await GeneratedCommandAsync(WhisparrBodyProjector.RefreshCatalogue(kind, entityId), ct)
            .ConfigureAwait(false);
}
