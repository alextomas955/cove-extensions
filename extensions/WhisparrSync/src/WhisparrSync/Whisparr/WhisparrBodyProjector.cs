using System.Globalization;
using System.Text.Json.Nodes;
using Whisparr5.Net.Client;
using Whisparr5.Net.Model;
using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

// Every acquisition-suppressing flag is set here from one constant, so an edit cannot set one and
// miss another. Each add resource declares exactly one and they differ: studio and performer a
// top-level flag, the scene resource one inside add-options and none at the top. A flag a resource
// does not declare is discarded, so sending it reports a suppression never applied.
//
// The two library columns the add writes are NOT NULL with no rule in front of them: a missing
// value answers a raw database message, not a validation failure. Both are always present.
internal static class WhisparrBodyProjector
{
    internal const bool NoAcquisition = false;

    // The spelling the instance was measured accepting an add-time date gate in. It reads the same
    // value back in a date-only spelling, so a later comparison compares dates, not strings.
    internal const string AfterDateFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    // How the editor resource spells a gate to remove.
    private const string NoDateGate = "";

    // The three search commands are the verbs that download.
    internal const string StudiosSearchCommand = "StudiosSearch";

    internal const string PerformersSearchCommand = "PerformersSearch";

    // The spelling the instance was measured accepting, together with the id-array member below
    // that it honours. A name the instance does not register is refused outright, and an id
    // member it does not declare is dropped, leaving the command to run over nothing.
    internal const string ScenesSearchCommand = "MoviesSearch";

    internal const string SceneIdsProperty = "movieIds";

    internal const string RefreshStudiosCommand = "RefreshStudios";

    // The quality and the language the instance answers a reading with, and the only two values it
    // treats as asking rather than stating.
    internal const int UnknownQualityId = 0;

    internal const int UnknownLanguageId = 0;

    internal const string RefreshPerformersCommand = "RefreshPerformers";

    // Asks the instance to read one file, by handing it the quality and the languages unstated. The
    // instance fills a member that is present and unknown and keeps one that is stated, so sending
    // the unknown members is what makes it read rather than accept. The route takes a list and is
    // handed one entry.
    internal static List<ManualImportReprocessResource> ReadOwnedFile(OwnedFilePlacement file)
        => [
            new ManualImportReprocessResource(
                id: 0,
                path: file.Path,
                movieId: file.EntityId,
                quality: new QualityModel(
                    quality: new Quality(id: UnknownQualityId),
                    revision: new Revision(varVersion: 1, real: 0, isRepack: false)),
                languages: new List<Language> { new(id: UnknownLanguageId) },
                releaseGroup: string.Empty,
                downloadId: string.Empty,
                indexerFlags: 0),
        ];

    // Throws on an unexpressed scope, which must never resolve to the one that marks a whole back
    // catalogue wanted.
    internal static StudioResource AddStudio(
        string foreignId, MonitorScope scope, AddDefaults defaults, DateTimeOffset now)
    {
        Require(foreignId, defaults);

        return new StudioResource(
            foreignId: foreignId,
            rootFolderPath: defaults.RootFolderPath,
            qualityProfileId: defaults.QualityProfileId,
            tags: new List<int>(),
            monitored: true,
            searchOnAdd: NoAcquisition,

            // A studio-only flag for movie-type items, needing a metadata link this product never
            // adds. Scenes are governed by the monitored flag alone.
            moviesMonitored: false,
            afterDate: AfterDateFor(scope, now) is { } afterDate
                ? new Option<string?>(afterDate)
                : default);
    }

    // The gate's absence is the whole catalogue, and null here means no gate. An add ignores an empty
    // value, so it leaves the member out.
    private static string? AfterDateFor(MonitorScope scope, DateTimeOffset now)
        => scope switch
        {
            MonitorScope.FutureScenes => now.ToString(AfterDateFormat, CultureInfo.InvariantCulture),
            MonitorScope.AllScenes => null,
            _ => throw new ArgumentOutOfRangeException(
                nameof(scope), scope, "This is not a monitor scope this product expresses."),
        };

    // Takes no scope: this product sets no date gate on a performer, so a monitored performer with
    // no gate is the whole catalogue.
    internal static PerformerResource AddPerformer(string foreignId, AddDefaults defaults)
    {
        Require(foreignId, defaults);

        return new PerformerResource(
            foreignId: foreignId,
            rootFolderPath: defaults.RootFolderPath,
            qualityProfileId: defaults.QualityProfileId,
            tags: new List<int>(),
            monitored: true,
            searchOnAdd: NoAcquisition);
    }

    // Tracks an entity's catalogue and wants none of it. The member that governs whether a catalogue
    // arrival is wanted defaults to true on the instance, so a body without it adds the entity and
    // marks every scene of it wanted, which is the opposite of what this add is for.
    //
    // No after date, because the whole catalogue is the point: the instance does not add a scene
    // older than that date at all, so a date here would hide most of what a reader is missing.
    //
    // The instance syncs a catalogue only for an entity whose monitored flag is set, so that flag is
    // what makes the entity's scenes listable at all. Movie-type items need a metadata link this
    // product never adds.
    internal static StudioResource TrackStudio(string foreignId, AddDefaults defaults)
    {
        Require(foreignId, defaults);

        return new StudioResource(
            foreignId: foreignId,
            rootFolderPath: defaults.RootFolderPath,
            qualityProfileId: defaults.QualityProfileId,
            tags: new List<int>(),
            monitored: true,
            whisparrMonitorNewItems: false,
            searchOnAdd: NoAcquisition,
            moviesMonitored: false);
    }

    internal static PerformerResource TrackPerformer(string foreignId, AddDefaults defaults)
    {
        Require(foreignId, defaults);

        return new PerformerResource(
            foreignId: foreignId,
            rootFolderPath: defaults.RootFolderPath,
            qualityProfileId: defaults.QualityProfileId,
            tags: new List<int>(),
            monitored: true,
            whisparrMonitorNewItems: false,
            searchOnAdd: NoAcquisition,
            moviesMonitored: false);
    }

    // The same pair of flags the tracking add sends, for an entity the instance already holds. The
    // date gate is cleared beside them, because a gate left on the studio keeps its older scenes out
    // of the catalogue this asks for.
    internal static StudioEditorResource TrackHeldStudio(int entityId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(entityId, 1);
        return new StudioEditorResource(
            studioIds: new List<int> { entityId },
            monitored: true,
            whisparrMonitorNewItems: false,
            searchOnAdd: NoAcquisition,
            afterDate: NoDateGate);
    }

    internal static PerformerEditorResource TrackHeldPerformer(int entityId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(entityId, 1);
        return new PerformerEditorResource(
            performerIds: new List<int> { entityId },
            monitored: true,
            whisparrMonitorNewItems: false);
    }

    // The monitor type covers the scene alone; the other types the instance declares widen what is
    // monitored beyond the item being registered. No profile is read off the parent entity: a scene the instance's own catalogue
    // refresh creates inherits its parent's profile from the instance.
    //
    // The title member carries the identifier because a scene add with no title is refused
    // outright. The instance validates it for emptiness and then replaces it with what its metadata
    // provider answers, so no value sent here survives. Both halves are pinned.
    //
    // The path is set only where the caller composed one, so a body without a folder carries the
    // member no more than it did before this product built folders, and the instance derives the
    // path from the root as it always has.
    //
    // A scene the library already holds is added unmonitored: monitored with no file is the state
    // Whisparr downloads, so a monitored add of an owned scene invites a duplicate.
    internal static MovieResource AddScene(string foreignId, bool monitored, AddDefaults defaults)
    {
        Require(foreignId, defaults);

        var body = new MovieResource(
            foreignId: foreignId,
            title: foreignId,
            rootFolderPath: defaults.RootFolderPath,
            qualityProfileId: defaults.QualityProfileId,
            tags: new List<int>(),
            monitored: monitored,
            addOptions: new AddMovieOptions(
                monitor: MonitorTypes.SceneOnly,
                addMethod: AddMovieMethod.Manual,
                searchForMovie: NoAcquisition));

        if (defaults.EntityFolderPath is { } folder)
        {
            body.Path = folder;
        }

        return body;
    }

    // Reads what is on disk under the path the instance already holds for the scene. Nothing is
    // written and no file is moved, and it is what replaces the file record a relocation rewrites
    // without reading: straight after a move the instance reports a file at the old name under the
    // new folder, which is a path nothing holds, and this is the call that corrects it.
    internal const string RescanSceneCommand = "RescanMovie";

    // A scalar id. The command declares no id array: one sent is dropped, and the command then
    // rescans every scene in the library.
    internal const string RescanSceneIdProperty = "movieId";

    internal static (string Name, JsonObject Payload) RescanScene(int sceneId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sceneId, 1);
        return (RescanSceneCommand, new JsonObject { [RescanSceneIdProperty] = sceneId });
    }

    // The resource the instance answered, changed in place. Rebuilding through the generated model
    // would name a fixed member set and drop the tags, the flags and whatever a later instance
    // build adds. Nothing here instructs a transfer: whether files move is a parameter of the
    // request, not of this body.
    //
    // Null where the answer carries no path to move from, which leaves the caller sending nothing.
    internal static JsonObject? MovedSceneFolder(
        JsonObject held, string instanceRoot, string? entityFolderPath)
    {
        ArgumentNullException.ThrowIfNull(held);

        if (held["path"]?.GetValue<string>() is not { Length: > 0 } heldPath)
        {
            return null;
        }

        var (path, root) = MovedEntityFolder.Composed(heldPath, instanceRoot, entityFolderPath);
        var body = (JsonObject)held.DeepClone();
        body["path"] = path;
        body["rootFolderPath"] = root;
        return body;
    }

    // An id array, which the refresh commands bind.
    internal static (string Name, JsonObject Payload) RefreshCatalogue(
        WhisparrEntityKind kind, int entityId)
        => kind switch
        {
            WhisparrEntityKind.Studio => Command(RefreshStudiosCommand, "studioIds", entityId),
            WhisparrEntityKind.Performer
                => Command(RefreshPerformersCommand, "performerIds", entityId),
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind), kind, "This is not an entity kind this product expresses."),
        };

    internal static (string Name, JsonObject Payload) RefreshPerformers(IReadOnlyList<int> performerIds)
        => Command(RefreshPerformersCommand, "performerIds", performerIds);

    // The ids and the visibility alone: the editor applies only the members a body carries, and the
    // monitored flags are the ones that would make the instance want a performer's scenes.
    internal static PerformerEditorResource ListPerformers(IReadOnlyList<int> performerIds)
    {
        ArgumentNullException.ThrowIfNull(performerIds);
        ArgumentOutOfRangeException.ThrowIfZero(performerIds.Count);

        return new PerformerEditorResource(
            performerIds: performerIds.ToList(),
            visibility: PerformerVisibility.Visible);
    }

    // This body makes an instance acquire, and only SearchMonitoredAsync composes it. One command
    // naming every entity: the id member is an array and the instance iterates all of
    // it. An id the instance does not hold fails the whole command and the answer names only the
    // first such id, so a caller composes this over entities it knows the instance holds.
    internal static (string Name, JsonObject Payload) SearchAllMonitored(
        WhisparrEntityKind kind, IReadOnlyList<int> entityIds)
        => kind switch
        {
            WhisparrEntityKind.Studio => Command(StudiosSearchCommand, "studioIds", entityIds),
            WhisparrEntityKind.Performer
                => Command(PerformersSearchCommand, "performerIds", entityIds),
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind), kind, "This is not an entity kind this product expresses."),
        };

    // This body makes an instance acquire, and only SearchScenesAsync composes it.
    internal static (string Name, JsonObject Payload) SearchScenes(IReadOnlyList<int> sceneIds)
        => Command(ScenesSearchCommand, SceneIdsProperty, sceneIds);

    // The import mode is the one that links when it can, which the instance labels a copy. The only
    // other mode moves the file out of the library, and is never composed. Whether a link is
    // possible is the reflect-owned planner's decision, made before it composes this.
    internal static (string Name, JsonObject Payload) AttachFiles(JsonNode files)
        => ("ManualImport", new JsonObject { ["files"] = files, ["importMode"] = "copy" });

    internal static (string Name, JsonObject Payload) Command(
        string name, string idsProperty, int entityId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(entityId, 1);
        return Command(name, idsProperty, (IReadOnlyList<int>)[entityId]);
    }

    // An empty array is refused rather than composed. The instance accepts a command whose id
    // array is empty and runs it over nothing, which a reader cannot tell from a search that found
    // nothing.
    internal static (string Name, JsonObject Payload) Command(
        string name, string idsProperty, IReadOnlyList<int> entityIds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(idsProperty);
        ArgumentNullException.ThrowIfNull(entityIds);
        ArgumentOutOfRangeException.ThrowIfZero(entityIds.Count);
        foreach (var entityId in entityIds)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(entityId, 1);
        }

        return (
            name,
            new JsonObject
            {
                [idsProperty] = new JsonArray([.. entityIds.Select(entityId => (JsonNode)entityId)]),
            });
    }

    // The flip sets the member that makes the instance want what its catalogue sync brings in to the
    // same value. Left out of a monitor, an entity added by Track only would still want nothing. Left
    // out of an unmonitor, the entity would want new scenes again as soon as anything turns its flag
    // back on. A monitor also turns the search flag off, because an entity added in the instance's own
    // interface with search-on-add ticked would search for every scene the sync brings in; an
    // unmonitor brings none in and leaves it. Every other field of the editor resource is nullable and an omitted one is not
    // applied, so the profile, root folder and tags the instance holds are left alone.
    internal static StudioEditorResource SetStudioMonitored(int entityId, bool monitored)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(entityId, 1);
        return new StudioEditorResource(
            studioIds: new List<int> { entityId },
            monitored: monitored,
            whisparrMonitorNewItems: monitored,
            searchOnAdd: monitored ? new Option<bool?>(NoAcquisition) : default);
    }

    // The flag and the gate in one request. The instance saves a studio a second time, in the
    // background, from the copy each write made, so of two writes sent in a row the first can undo
    // the second.
    internal static StudioEditorResource MonitorStudioAt(
        int entityId, MonitorScope scope, DateTimeOffset now)
    {
        var body = WithScope(entityId, scope, now);
        body.Monitored = true;
        body.WhisparrMonitorNewItems = true;
        return body;
    }

    // The patch resource declares the flag and no other member, so everything else the instance
    // holds for that scene is left alone. The scene is named by the route's own segment.
    internal static MoviePatchResource SceneMonitorPatch(bool monitored)
        => new(monitored: monitored);

    // The instance validates the display title as non-empty and binds it as movieTitle, so a body
    // carrying the identifier alone, or a plain title, is refused before anything is written. The
    // instance keeps what is sent as the name its exclusion list shows, so a scene with no title of
    // its own is named by its identifier. The type is stated rather than left to the instance's
    // default, which is the instance's to change.
    internal static ImportListExclusionResource SceneExclusion(string foreignId, string? title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(foreignId);
        return new ImportListExclusionResource(
            foreignId: foreignId,
            movieTitle: string.IsNullOrWhiteSpace(title) ? $"Scene {foreignId}" : title.Trim(),
            type: ImportExclusionType.Scene);
    }

    // The instance replaces the whole row with what is sent, so every member is stated.
    internal static ImportListExclusionResource PersonsSceneExclusion(
        int exclusionId, string foreignId, string? title)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(exclusionId, 1);
        var body = SceneExclusion(foreignId, title);
        body.Id = exclusionId;
        body.Reason = ImportExclusionReason.Manual;
        return body;
    }

    internal static PerformerEditorResource SetPerformerMonitored(int entityId, bool monitored)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(entityId, 1);
        return new PerformerEditorResource(
            performerIds: new List<int> { entityId },
            monitored: monitored,
            whisparrMonitorNewItems: monitored,
            searchOnAdd: monitored ? new Option<bool?>(NoAcquisition) : default);
    }

    // The editor resource leaves an omitted gate alone and clears one sent empty. The search flag is
    // sent off for the reason a monitor sends it off.
    internal static StudioEditorResource WithScope(int entityId, MonitorScope scope, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(entityId, 1);
        return new StudioEditorResource(
            studioIds: new List<int> { entityId },
            searchOnAdd: NoAcquisition,
            afterDate: AfterDateFor(scope, now) ?? NoDateGate);
    }

    // A zero quality profile id is refused here: an entity added with one monitors and can never
    // acquire anything.
    private static void Require(string foreignId, AddDefaults defaults)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(foreignId);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaults.RootFolderPath);
        ArgumentOutOfRangeException.ThrowIfLessThan(defaults.QualityProfileId, 1);
    }

    // Whether the quality the instance answered for a file it was asked to read is a reading of that
    // file. The submit that attaches the file requires a quality, and the instance is handed the
    // unknown quality when it is asked to read one. It answers that one back unchanged where it read
    // none, so the value it was given is the one answer that states nothing.
    internal static bool StatesAQuality(JsonObject quality)
        => quality["quality"] is JsonObject named
            && named["id"] is JsonValue id
            && id.TryGetValue<int>(out var value)
            && value != UnknownQualityId;
}
