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
    // The start of the day. Whisparr reads a release date as midnight, so a scene released today counts as
    // older than any later time today.
    private const string AfterDateFormat = "yyyy-MM-dd'T'00:00:00'Z'";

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

    // A null scope tracks the entity's catalogue and wants none of it. The member that decides
    // whether a new scene is wanted defaults to true in Whisparr, so a tracking body without it
    // marks every scene of the entity wanted.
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
            afterDate: AddedGate(scope, now));
    }

    // An add ignores an empty value, so it leaves the member out.
    private static Option<string?> AddedGate(MonitorScope? scope, DateTimeOffset now)
        => scope is { } wanted && AfterDateFor(wanted, now) is { } afterDate
            ? new Option<string?>(afterDate)
            : default;

    private static Option<bool?> OffWhere(bool tracksOnly)
        => tracksOnly ? new Option<bool?>(false) : default;

    // Null means no gate, which is the whole catalogue.
    private static string? AfterDateFor(MonitorScope scope, DateTimeOffset now)
        => scope switch
        {
            MonitorScope.FutureScenes => now.UtcDateTime.ToString(AfterDateFormat, CultureInfo.InvariantCulture),
            MonitorScope.AllScenes => null,
            _ => throw new ArgumentOutOfRangeException(
                nameof(scope), scope, "This is not a monitor scope this product expresses."),
        };

    internal static PerformerResource AddPerformer(
        string foreignId, MonitorScope? scope, AddDefaults defaults, DateTimeOffset now)
    {
        Require(foreignId, defaults);

        return new PerformerResource(
            foreignId: foreignId,
            rootFolderPath: defaults.RootFolderPath,
            qualityProfileId: defaults.QualityProfileId,
            tags: new List<int>(),
            monitored: true,
            whisparrMonitorNewItems: OffWhere(scope is null),
            searchOnAdd: NoAcquisition,
            moviesMonitored: OffWhere(scope is null),
            afterDate: AddedGate(scope, now));
    }

    // For an entity Whisparr already holds. The date gate is cleared too, because with no tag name
    // in Whisparr's settings one left on the studio keeps its older scenes out of the catalogue.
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
    // Whisparr takes an item with no type for a movie, and refuses it a folder that another item has. Scenes
    // can share one.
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
            itemType: ItemType.Scene,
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
    internal const string RescanSceneCommand = "RescanMovie";

    // A scalar id. Whisparr drops an id array on this command, and then rescans every scene in the
    // library.
    internal const string RescanSceneIdProperty = "movieId";

    internal static (string Name, JsonObject Payload) RescanScene(int sceneId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sceneId, 1);
        return (RescanSceneCommand, new JsonObject { [RescanSceneIdProperty] = sceneId });
    }

    internal static (string Name, JsonObject Payload) RescanEverything() => (RescanSceneCommand, new JsonObject());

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

    internal const string ImportCommand = "ManualImport";

    // The import mode that links when it can, which Whisparr labels a copy. The only other mode
    // moves the file out of the library, and must never be sent.
    internal static (string Name, JsonObject Payload) AttachFiles(IReadOnlyList<FileToAttach> files)
        => (
            ImportCommand,
            new JsonObject
            {
                ["files"] = new JsonArray([.. files.Select(AttachedFile)]),
                ["importMode"] = "copy",
            });

    // file is one row of Whisparr's own answer about the download. The download id makes Whisparr take
    // the download off its queue.
    internal static (string Name, JsonObject Payload) ImportDownload(
        string downloadId, int sceneId, JsonObject file)
        => (
            ImportCommand,
            new JsonObject
            {
                ["files"] = new JsonArray(new JsonObject
                {
                    ["path"] = file["path"]!.DeepClone(),
                    ["folderName"] = file["folderName"]?.DeepClone(),
                    ["quality"] = file["quality"]!.DeepClone(),
                    ["languages"] = file["languages"]?.DeepClone() ?? new JsonArray(),
                    ["releaseGroup"] = file["releaseGroup"]?.DeepClone(),
                    ["indexerFlags"] = file["indexerFlags"]?.DeepClone() ?? 0,
                    ["downloadId"] = downloadId,
                    ["movieId"] = sceneId,
                }),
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

    // The flag and the gate in one request. Whisparr saves an entity a second time, in the
    // background, from the copy each write made, so of two writes sent in a row the first can undo
    // the second.
    //
    // The editor leaves an omitted gate alone and clears one sent empty.
    internal static StudioEditorResource MonitorStudioAt(
        int entityId, MonitorScope scope, DateTimeOffset now)
    {
        var body = SetStudioMonitored(entityId, monitored: true);
        body.AfterDate = AfterDateFor(scope, now) ?? NoDateGate;
        return body;
    }

    internal static PerformerEditorResource MonitorPerformerAt(
        int entityId, MonitorScope scope, DateTimeOffset now)
    {
        var body = SetPerformerMonitored(entityId, monitored: true);
        body.AfterDate = AfterDateFor(scope, now) ?? NoDateGate;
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

    // Whisparr refuses an empty title, and shows the title in its exclusion list, so an item with
    // none is named by its identifier. The title is bound as movieTitle for every type. Whisparr looks
    // an item up on the list by its identifier and its type together.
    internal static ImportListExclusionResource SceneExclusion(
        string foreignId, string? title, WhisparrItemType itemType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(foreignId);
        var (type, kind) = itemType is WhisparrItemType.Movie
            ? (ImportExclusionType.Movie, "Movie")
            : (ImportExclusionType.Scene, "Scene");
        return new ImportListExclusionResource(
            foreignId: foreignId,
            movieTitle: string.IsNullOrWhiteSpace(title) ? $"{kind} {foreignId}" : title.Trim(),
            type: type);
    }

    // Whisparr replaces the whole row with what is sent, so every member is stated.
    internal static ImportListExclusionResource PersonsSceneExclusion(
        int exclusionId, string foreignId, string? title, WhisparrItemType itemType)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(exclusionId, 1);
        var body = SceneExclusion(foreignId, title, itemType);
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

    // An entity added with a zero quality profile id can never download anything.
    private static void Require(string foreignId, AddDefaults defaults)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(foreignId);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaults.RootFolderPath);
        ArgumentOutOfRangeException.ThrowIfLessThan(defaults.QualityProfileId, 1);
    }
}
