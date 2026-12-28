using System.Globalization;
using System.Text.Json.Nodes;
using Whisparr5.Net.Client;
using Whisparr5.Net.Model;
using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

// Every flag that stops an add from downloading is set here from one constant. Each add resource
// declares one, and they differ: studio and performer a top-level flag, the scene resource one
// inside add-options. Whisparr discards a flag the resource does not declare, with no error.
//
// The two library columns the add writes are NOT NULL with no validation in front of them, so both
// are always present.
internal static class WhisparrBodyProjector
{
    private const bool NoAcquisition = false;

    // How Whisparr accepts a date gate. It answers the same value back as a date only, so compare
    // dates, not strings.
    private const string AfterDateFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    // How the editor resource spells a gate to remove.
    private const string NoDateGate = "";

    // The three search commands are the ones that download.
    private const string StudiosSearchCommand = "StudiosSearch";

    private const string PerformersSearchCommand = "PerformersSearch";

    // Whisparr refuses a command name it does not register, and drops an id member it does not
    // declare, which leaves the command to run over nothing.
    private const string ScenesSearchCommand = "MoviesSearch";

    private const string SceneIdsProperty = "movieIds";

    internal const string RefreshStudiosCommand = "RefreshStudios";

    internal const string RefreshPerformersCommand = "RefreshPerformers";

    // A null scope tracks the studio's catalogue and wants none of it. The member that decides
    // whether a new scene is wanted defaults to true in Whisparr, so a tracking body without it
    // marks every scene of the studio wanted. A tracking add has no after date, because Whisparr
    // does not add a scene older than that date at all.
    //
    // Both adds set the monitored flag, because Whisparr reads in a catalogue only for an entity
    // that has it.
    //
    // Throws on an unknown scope, which must never become the one that marks a whole back catalogue
    // wanted.
    internal static StudioResource AddStudio(
        string foreignId, MonitorScope? scope, AddDefaults defaults, DateTimeOffset now)
    {
        Require(foreignId, defaults);

        return new StudioResource(
            foreignId: foreignId,
            rootFolderPath: defaults.RootFolderPath,
            qualityProfileId: defaults.QualityProfileId,
            tags: new List<int>(),
            monitored: true,
            whisparrMonitorNewItems: OffWhere(scope is null),
            searchOnAdd: NoAcquisition,

            // Covers movie-type items only. Scenes follow the monitored flag.
            moviesMonitored: false,
            afterDate: scope is { } wanted && AfterDateFor(wanted, now) is { } afterDate
                ? new Option<string?>(afterDate)
                : default);
    }

    private static Option<bool?> OffWhere(bool tracksOnly)
        => tracksOnly ? new Option<bool?>(false) : default;

    // Null means no gate, which is the whole catalogue. An add ignores an empty value, so it leaves
    // the member out.
    private static string? AfterDateFor(MonitorScope scope, DateTimeOffset now)
        => scope switch
        {
            MonitorScope.FutureScenes => now.ToString(AfterDateFormat, CultureInfo.InvariantCulture),
            MonitorScope.AllScenes => null,
            _ => throw new ArgumentOutOfRangeException(
                nameof(scope), scope, "This is not a monitor scope this product expresses."),
        };

    // Takes no scope. A date gate on a performer would put its older scenes on the exclusion list,
    // so a performer that wants only new scenes is tracked first and monitored once its older
    // scenes are listed.
    internal static PerformerResource AddPerformer(string foreignId, bool tracksOnly, AddDefaults defaults)
    {
        Require(foreignId, defaults);

        return new PerformerResource(
            foreignId: foreignId,
            rootFolderPath: defaults.RootFolderPath,
            qualityProfileId: defaults.QualityProfileId,
            tags: new List<int>(),
            monitored: true,
            whisparrMonitorNewItems: OffWhere(tracksOnly),
            searchOnAdd: NoAcquisition,
            moviesMonitored: OffWhere(tracksOnly));
    }

    // For an entity Whisparr already holds. The date gate is cleared too, because one left on the
    // studio keeps its older scenes out of the catalogue.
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
            whisparrMonitorNewItems: false,
            searchOnAdd: NoAcquisition,
            afterDate: NoDateGate);
    }

    // The monitor type covers the scene alone. The other types also monitor other items.
    //
    // The title carries the identifier, because a scene add with no title is refused. Whisparr then
    // replaces it with the one from its metadata source.
    //
    // Without a path, Whisparr derives it from the root.
    //
    // A scene the library already holds is added unmonitored, because Whisparr downloads a
    // monitored scene with no file.
    internal static MovieResource AddScene(
        string foreignId, bool monitored, AddDefaults defaults, string? folder)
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

        if (folder is not null)
        {
            body.Path = folder;
        }

        return body;
    }

    // Makes Whisparr read what is on disk under the path it holds for the scene. No file is moved.
    // Straight after a move Whisparr reports the old file name under the new folder, where nothing
    // is, and this corrects it.
    private const string RescanSceneCommand = "RescanMovie";

    // A scalar id. Whisparr drops an id array on this command, and then rescans every scene in the
    // library.
    private const string RescanSceneIdProperty = "movieId";

    internal static (string Name, JsonObject Payload) RescanScene(int sceneId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sceneId, 1);
        return (RescanSceneCommand, new JsonObject { [RescanSceneIdProperty] = sceneId });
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

    // The ids and the visibility alone. The editor applies only the members a body carries, and the
    // monitored flags would make Whisparr want a performer's scenes.
    internal static PerformerEditorResource ListPerformers(IReadOnlyList<int> performerIds)
    {
        ArgumentOutOfRangeException.ThrowIfZero(performerIds.Count);

        return new PerformerEditorResource(
            performerIds: performerIds.ToList(),
            visibility: PerformerVisibility.Visible);
    }

    // Makes Whisparr download, and only SearchMonitoredAsync composes it. An id Whisparr does not
    // hold fails the whole command, so a caller passes only entities it knows Whisparr holds.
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

    // Makes Whisparr download, and only SearchScenesAsync composes it.
    internal static (string Name, JsonObject Payload) SearchScenes(IReadOnlyList<int> sceneIds)
        => Command(ScenesSearchCommand, SceneIdsProperty, sceneIds);

    // The import mode that links when it can, which Whisparr labels a copy. The only other mode
    // moves the file out of the library, and must never be sent.
    internal static (string Name, JsonObject Payload) AttachFiles(IReadOnlyList<FileToAttach> files)
        => (
            "ManualImport",
            new JsonObject
            {
                ["files"] = new JsonArray([.. files.Select(AttachedFile)]),
                ["importMode"] = "copy",
            });

    // Whisparr finds the scene by its own movie id and needs nothing else.
    private static JsonObject AttachedFile(FileToAttach file)
        => new()
        {
            ["path"] = file.Path,
            ["folderName"] = file.FolderName,
            ["quality"] = file.Reading.Quality.DeepClone(),
            ["languages"] = file.Reading.Languages.DeepClone(),
            ["releaseGroup"] = string.Empty,
            ["indexerFlags"] = 0,
            ["movieId"] = file.EntityId,
        };

    internal static (string Name, JsonObject Payload) Command(
        string name, string idsProperty, int entityId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(entityId, 1);
        return Command(name, idsProperty, (IReadOnlyList<int>)[entityId]);
    }

    // Whisparr accepts a command with an empty id array and runs it over nothing, which looks like
    // a search that found nothing. So an empty array is refused here.
    internal static (string Name, JsonObject Payload) Command(
        string name, string idsProperty, IReadOnlyList<int> entityIds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(idsProperty);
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

    // Whether new scenes are wanted follows the flag. Left out of a monitor, an entity added by
    // Track only would still want nothing. Left out of an unmonitor, the entity would want new
    // scenes again as soon as anything turns its flag back on.
    //
    // A monitor also turns the search flag off, because an entity added in Whisparr's own interface
    // with search-on-add ticked would search for every scene the read brings in. The editor does
    // not apply an omitted member, so the profile, root folder and tags stay.
    internal static StudioEditorResource SetStudioMonitored(int entityId, bool monitored)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(entityId, 1);
        return new StudioEditorResource(
            studioIds: new List<int> { entityId },
            monitored: monitored,
            whisparrMonitorNewItems: monitored,
            searchOnAdd: monitored ? new Option<bool?>(NoAcquisition) : default);
    }

    // The flag and the gate in one request. Whisparr saves a studio a second time, in the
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

    // The id and the profile alone. A full put with a member missing changes what it leaves out.
    internal static StudioEditorResource SetStudioQualityProfile(int entityId, int qualityProfileId)
        => new(studioIds: new List<int> { entityId }, qualityProfileId: qualityProfileId);

    internal static PerformerEditorResource SetPerformerQualityProfile(int entityId, int qualityProfileId)
        => new(performerIds: new List<int> { entityId }, qualityProfileId: qualityProfileId);

    internal static MovieEditorResource SetSceneQualityProfile(int sceneId, int qualityProfileId)
        => new(movieIds: new List<int> { sceneId }, qualityProfileId: qualityProfileId);

    // The patch resource declares the flag and no other member, so everything else Whisparr holds
    // for the scene stays.
    internal static MoviePatchResource SceneMonitorPatch(bool monitored)
        => new(monitored: monitored);

    // Whisparr refuses an empty title, and shows the title in its exclusion list, so a scene with
    // none is named by its identifier. The title is bound as movieTitle. The type is stated,
    // because the default is Whisparr's to change.
    internal static ImportListExclusionResource SceneExclusion(string foreignId, string? title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(foreignId);
        return new ImportListExclusionResource(
            foreignId: foreignId,
            movieTitle: string.IsNullOrWhiteSpace(title) ? $"Scene {foreignId}" : title.Trim(),
            type: ImportExclusionType.Scene);
    }

    // Whisparr replaces the whole row with what is sent, so every member is stated.
    internal static ImportListExclusionResource PersonsSceneExclusion(
        int exclusionId, string foreignId, string? title)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(exclusionId, 1);
        var body = SceneExclusion(foreignId, title);
        body.Id = exclusionId;
        body.Reason = ImportExclusionReason.Manual;
        return body;
    }

    // A monitor also takes off a date gate set in Whisparr, which would keep older scenes out.
    internal static PerformerEditorResource SetPerformerMonitored(int entityId, bool monitored)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(entityId, 1);

        return new PerformerEditorResource(
            performerIds: new List<int> { entityId },
            monitored: monitored,
            whisparrMonitorNewItems: monitored,
            searchOnAdd: monitored ? new Option<bool?>(NoAcquisition) : default,
            afterDate: monitored ? new Option<string?>(NoDateGate) : default);
    }

    // The editor leaves an omitted gate alone and clears one sent empty. The search flag is sent
    // off for the reason a monitor sends it off.
    internal static StudioEditorResource WithScope(int entityId, MonitorScope scope, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(entityId, 1);
        return new StudioEditorResource(
            studioIds: new List<int> { entityId },
            searchOnAdd: NoAcquisition,
            afterDate: AfterDateFor(scope, now) ?? NoDateGate);
    }

    // An entity added with a zero quality profile id can never download anything.
    private static void Require(string foreignId, AddDefaults defaults)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(foreignId);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaults.RootFolderPath);
        ArgumentOutOfRangeException.ThrowIfLessThan(defaults.QualityProfileId, 1);
    }
}
