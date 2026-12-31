using System.Net;
using System.Text.Json.Nodes;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>A scene Whisparr's own metadata names, whether or not it is in Whisparr.</summary>
internal sealed record KnownScene(
    string ForeignId, string Title, string Date, string? StudioId, IReadOnlyList<string> PerformerIds);

internal sealed partial class WhisparrDouble
{
    private readonly Dictionary<string, KnownScene> _known = new(StringComparer.Ordinal);

    public List<JsonObject> Scenes { get; } = [];

    public List<JsonObject> SceneFiles { get; } = [];

    /// <summary>Names a scene in the metadata Whisparr adds from.</summary>
    public KnownScene Knows(
        string foreignId, string? studioId = null, IReadOnlyList<string>? performerIds = null,
        string title = "Example Scene", string date = "2020-01-01")
        => _known[foreignId] = new KnownScene(foreignId, title, date, studioId, performerIds ?? []);

    /// <summary>
    /// Has the folder of a scene hold performer names, which Whisparr reads only after the add. Its own
    /// refresh of a new scene then changes the folder.
    /// </summary>
    public void NamesPerformersInFolders()
        => Naming["sceneFolderFormat"] = "{Scene Performers}/{Studio CleanTitle}";

    /// <summary>
    /// Adds the scene to Whisparr, as an earlier add would have. What it names and Whisparr does
    /// not hold comes with it: the studio unmonitored, and each performer unmonitored and hidden.
    /// </summary>
    public JsonObject Holds(KnownScene scene, bool monitored = true, string rootFolder = RootFolder)
    {
        var row = Captured("POST movie").AsObject();
        row["id"] = Next();
        row["foreignId"] = scene.ForeignId;
        row["stashId"] = scene.ForeignId;
        row["titleSlug"] = scene.ForeignId;
        row["title"] = scene.Title;
        row["sortTitle"] = scene.Title.ToLowerInvariant();
        row["releaseDate"] = scene.Date + "T00:00:00Z";
        row["studioForeignId"] = scene.StudioId;
        row["performerForeignIds"] = new JsonArray([.. scene.PerformerIds.Select(id => (JsonNode)id)]);
        row["performerNames"] = new JsonArray([.. scene.PerformerIds.Select(_ => (JsonNode)"Example Performer")]);
        row["monitored"] = monitored;
        row["rootFolderPath"] = rootFolder;
        row.Remove("addOptions");
        MoveTo(row, $"{rootFolder}/scenes/{scene.Title} [{scene.ForeignId}]");
        Scenes.Add(row);
        if (scene.StudioId is { } studioId && Find(Studios, studioId) is null)
        {
            HoldsStudio(studioId, monitored: false);
        }

        foreach (var performerId in scene.PerformerIds.Where(id => Find(Performers, id) is null))
        {
            HoldsPerformer(performerId, monitored: false)["visibility"] = "hidden";
        }

        return row;
    }

    /// <summary>
    /// Has Whisparr add a scene again as a read of its studio does that still runs. Whisparr refreshes the
    /// scene inside that command, which goes on after it.
    /// </summary>
    public JsonObject AddsWhileItReads(JsonObject scene)
    {
        scene["addOptions"] = new JsonObject { ["searchForMovie"] = false, ["addMethod"] = "studio" };
        RefreshesItself(scene, foldersAreMadeByCove: false, command: null);
        return HoldsCommand("RefreshStudios", "studioIds", 1, "started");
    }

    public JsonObject SceneRow(string foreignId) => Scenes.Single(row => Text(row, "foreignId") == foreignId);

    public JsonObject HoldsFile(JsonObject scene, string path, long size)
    {
        var folder = Text(scene, "path") + "/";
        var file = Captured("GET moviefile").AsArray()[0]!.DeepClone().AsObject();
        file["id"] = Next();
        file["movieId"] = Id(scene);
        file["path"] = path;
        file["relativePath"] = path.StartsWith(folder, StringComparison.Ordinal) ? path[folder.Length..] : path;
        file["size"] = size;
        _lost.Remove(Id(scene));
        _contents[Id(scene)] = OnThisMachine(path) is { } real && File.Exists(real) ? File.ReadAllText(real) : null;
        SceneFiles.RemoveAll(old => Number(old, "movieId") == Id(scene));
        SceneFiles.Add(file);
        scene["hasFile"] = true;
        scene["movieFile"] = file.DeepClone();
        scene["movieFileId"] = Id(file);
        scene["sizeOnDisk"] = size;
        return file;
    }

    /// <summary>
    /// Whisparr compares the quality of the file with the one the profile of the scene stops at. The
    /// answer for a scene carries that, and only there.
    /// </summary>
    public void HoldsFileBelowTheCutoff(JsonObject scene, bool isBelow = true)
    {
        HoldsFile(scene, Text(scene, "path") + "/scene.mp4", size: 1000);
        scene["movieFile"]!["qualityCutoffNotMet"] = isBelow;
    }

    /// <summary>Whisparr has looked for the file of the scene and did not find it.</summary>
    public void LosesFile(string foreignId)
    {
        var scene = SceneRow(foreignId);
        SceneFiles.RemoveAll(file => Number(file, "movieId") == Id(scene));
        scene["hasFile"] = false;
        scene.Remove("movieFile");
        scene["movieFileId"] = 0;
        scene["sizeOnDisk"] = 0;
    }

    // Whisparr stores a file by its name below the scene's folder, and does not look for it when the folder
    // changes.
    private void FilesFollow(JsonObject scene)
    {
        foreach (var file in SceneFiles.Where(file => Number(file, "movieId") == Id(scene)
            && !Text(file, "relativePath")!.StartsWith('/')))
        {
            file["path"] = Text(scene, "path") + "/" + Text(file, "relativePath");
            scene["movieFile"] = file.DeepClone();
        }
    }

    // What the file that Whisparr recorded last for each scene held, as its hash of the file says.
    private readonly Dictionary<int, string?> _contents = [];

    // What each scene whose file was gone had. Whisparr remembers it until the scene gets a file.
    private readonly Dictionary<int, string> _lost = [];

    /// <summary>Has Whisparr read the folder of the scene again, as it does by itself once a day.</summary>
    public void Rescans(string foreignId) => ReadsFolderOf(SceneRow(foreignId));

    // Of the files in the folder that no scene has, Whisparr gives one back to the scene that lost it, and has
    // that scene use the folder.
    private void ReadsFolderOf(JsonObject scene)
    {
        FindsFileOf(scene);
        if (OnThisMachine(Text(scene, "path")!) is not { } folder || !Directory.Exists(folder))
        {
            return;
        }

        foreach (var real in Directory.GetFiles(folder))
        {
            var path = Text(scene, "path") + "/" + Path.GetFileName(real);
            var content = File.ReadAllText(real);
            if (SceneFiles.TrueForAll(file => Text(file, "path") != path)
                && Scenes.Find(one => _lost.GetValueOrDefault(Id(one)) == content) is { } loser)
            {
                MoveTo(loser, Text(scene, "path")!);
                HoldsFile(loser, path, content.Length);
            }
        }
    }

    // Whisparr drops its record of a file that is not in the folder. It finds one that was renamed there by
    // its content, and takes no file that another scene has.
    private void FindsFileOf(JsonObject scene)
    {
        if (OnThisMachine(Text(scene, "path")!) is not { } folder
            || !SceneFiles.Exists(file => Number(file, "movieId") == Id(scene)
                && !File.Exists(folder + "/" + Path.GetFileName(Text(file, "path")))))
        {
            return;
        }

        LosesFile(Text(scene, "foreignId")!);
        if (_contents[Id(scene)] is { } lost)
        {
            _lost[Id(scene)] = lost;
        }

        var held = Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
        var renamed = held
            .Select(file => Text(scene, "path") + "/" + Path.GetFileName(file))
            .FirstOrDefault(file => SceneFiles.TrueForAll(other => Text(other, "path") != file)
                && File.ReadAllText(OnThisMachine(file)!) == _contents[Id(scene)]);
        if (renamed is not null)
        {
            HoldsFile(scene, renamed, new FileInfo(OnThisMachine(renamed)!).Length);
        }
    }

    private HttpResponseMessage? SceneRoutes(SentRequest sent)
    {
        switch (sent.ToString())
        {
            case "GET movie" when sent.Query("foreignId") is { } foreignId:
                return Ok(ListOf(Scenes.Where(scene => Text(scene, "foreignId") == foreignId)));
            case "POST movie":
                return AddScene(sent.Json!.AsObject());
            case "POST movie/list":
                return Ok(ListOf(Scenes.Where(scene => Names(sent, scene))));
            case "POST movie/bulk":
                return Ok(ListOf(Scenes.Where(scene => sent.Json!.AsArray().Any(id => id!.GetValue<int>() == Id(scene)))));
            case "PUT movie/editor":
                return EditEntities(sent.Json!.AsObject(), Scenes, "movieIds");
            case "GET moviefile":
                return Ok(ListOf(SceneFiles.Where(file => Spelled(Number(file, "movieId")) == sent.Query("movieId"))));
        }

        if (sent.Method == HttpMethod.Delete && IdUnder(sent, "moviefile") is { } fileId)
        {
            return DeleteFile(SceneFiles.Single(file => Id(file) == fileId));
        }

        if (IdUnder(sent, "movie") is not { } id)
        {
            return null;
        }

        if (Scenes.Find(scene => Id(scene) == id) is not { } held)
        {
            return sent.Method == HttpMethod.Get
                ? NotFound()
                : Json(
                    HttpStatusCode.NotFound,
                    Captured("PATCH movie", 404).ToJsonString().Replace("9999", Spelled(id), StringComparison.Ordinal));
        }

        if (sent.Method == HttpMethod.Patch)
        {
            Apply(held, sent.Json!.AsObject());
            _ownRefreshes.ForEach(refresh => refresh.IsChangedMeanwhile(held));
            return Ok(held);
        }

        if (sent.Method == HttpMethod.Put)
        {
            var body = sent.Json!.AsObject();
            if (WrongPathIn(body, id) is { } wrong)
            {
                return BadRequest([wrong]);
            }

            Apply(held, body);
            MoveTo(held, Text(body, "path")!);
            FilesFollow(held);
            return Accepted(held);
        }

        return Ok(held);
    }

    // Whisparr deletes the file at the path of the record too, where the folder of the scene is there.
    private HttpResponseMessage DeleteFile(JsonObject file)
    {
        var scene = Scenes.Single(scene => Id(scene) == Number(file, "movieId"));
        if (OnThisMachine(Text(scene, "path")!) is { } folder && Directory.Exists(folder))
        {
            File.Delete(OnThisMachine(Text(file, "path")!)!);
        }

        SceneFiles.Remove(file);
        if (!SceneFiles.Exists(one => Number(one, "movieId") == Id(scene)))
        {
            LosesFile(Text(scene, "foreignId")!);
        }

        return Ok(new JsonObject());
    }

    // Only scenes share a folder, and an item that names no type is taken for a movie. No item can have a root
    // folder itself.
    private JsonNode? WrongPathIn(JsonObject body, int? id = null)
    {
        if (Text(body, "path") is not { } path)
        {
            return null;
        }

        if (RootFolders.OfType<JsonObject>().Any(root => Text(root, "path")!.TrimEnd('/') == path.TrimEnd('/')))
        {
            return Refused("RootFolderValidator", "Path", path, $"Path '{path}' is already configured as a root folder");
        }

        return Scenes.Exists(row => Id(row) != id
            && Text(row, "path") == path
            && (Text(body, "itemType") != "scene" || Text(row, "itemType") != "scene"))
            ? Refused("MoviePathValidator", "Path", path, $"Path '{path}' is already configured for an existing movie")
            : null;
    }

    private HttpResponseMessage AddScene(JsonObject body)
    {
        var foreignId = Text(body, "foreignId")!;
        var wrong = WrongIn(body);
        if (string.IsNullOrEmpty(Text(body, "title")))
        {
            wrong.Add(Parsed("scene-add-titleless-refusal")[0]!.DeepClone());
        }

        if (Find(Scenes, foreignId) is not null)
        {
            wrong.Add(Refused(
                "MovieExistsValidator", "Foreign Id", foreignId, "This item has already been added"));
        }

        if (WrongPathIn(body) is { } wrongPath)
        {
            wrong.Add(wrongPath);
        }

        if (wrong.Count > 0)
        {
            return BadRequest(wrong);
        }

        if (!_known.TryGetValue(foreignId, out var known))
        {
            return Json(HttpStatusCode.BadRequest, ProbeFixtures.Read(Recorded + "scene-add-unknown-identifier.json"));
        }

        // An add of an excluded scene is taken as it is asked for, and ends the exclusion. The first add
        // of a scene older than a date excludes it, or takes it unmonitored where the settings name a tag.
        var gated = Exclusions.RemoveAll(row => Text(row, "foreignId") == foreignId) == 0 ? GateOver(known) : null;
        if (gated is not null && !NamesTagFor(gated))
        {
            Excludes(foreignId, gated);
            return Json(HttpStatusCode.Conflict, Captured("POST movie", 409).ToJsonString());
        }

        var row = Holds(known, rootFolder: Text(body, "rootFolderPath") ?? RootFolder);
        Apply(row, body);
        row["addOptions"] = body["addOptions"]!.DeepClone();
        row["monitored"] = gated is null && Flag(body, "monitored");
        row["title"] = known.Title;
        MoveTo(row, Text(body, "path") ?? Text(row, "path")!);
        var answer = Created(row);
        RefreshesItself(
            row,
            foldersAreMadeByCove: Text(body, "path") is not null,
            HoldsCommand("RefreshMovie", "movieIds", Id(row), "queued"));
        return answer;
    }

    // Whisparr adds the scenes its metadata lists for a monitored entity, wanted or not as the entity
    // says. One older than a date is excluded, or unmonitored where the settings name a tag.
    private void SyncCatalogue(string command, JsonObject body)
    {
        var (held, ids, isStudio) = command switch
        {
            "RefreshStudios" => (Studios, "studioIds", true),
            "RefreshPerformers" => (Performers, "performerIds", false),
            _ => ([], "", false),
        };

        // A scene it adds brings the performers it credits, into the list read here.
        foreach (var entity in held.Where(row => Flag(row, "monitored")
            && body[ids]!.AsArray().Any(id => id!.GetValue<int>() == Id(row))).ToList())
        {
            var foreignId = Text(entity, "foreignId")!;
            foreach (var scene in _known.Values.Where(known => Find(Scenes, known.ForeignId) is null
                && Find(Exclusions, known.ForeignId) is null
                && (isStudio ? known.StudioId == foreignId : known.PerformerIds.Contains(foreignId))))
            {
                var gated = GateOver(scene);
                if (gated is not null && !NamesTagFor(gated))
                {
                    Excludes(scene.ForeignId, gated);
                    continue;
                }

                var added = Holds(
                    scene,
                    gated is null && Flag(entity, "whisparrMonitorNewItems"),
                    Text(entity, "rootFolderPath")!);
                added["qualityProfileId"] = Number(entity, "qualityProfileId");
            }
        }
    }

    private bool NamesTagFor(string gated)
        => !string.IsNullOrEmpty(Text(
            HostSettings,
            gated == "studioAfterDate"
                ? "whisparrAlwaysExcludeStudiosAfterTag"
                : "whisparrAlwaysExcludePerformersAfterTag"));

    private string? GateOver(KnownScene scene)
    {
        if (scene.StudioId is { } studioId && IsBefore(scene, Find(Studios, studioId)))
        {
            return "studioAfterDate";
        }

        return scene.PerformerIds.Any(id => IsBefore(scene, Find(Performers, id))) ? "performerAfterDate" : null;
    }

    private static bool IsBefore(KnownScene scene, JsonObject? entity)
        => entity is not null
            && Text(entity, "afterDate") is { Length: >= 10 } gate
            && string.CompareOrdinal(scene.Date, gate[..10]) < 0;

    private static void MoveTo(JsonObject scene, string path)
    {
        scene["path"] = path;
        scene["folderName"] = path;
    }

    // The one route whose rows leave these out, so a scene's file is not named here.
    private static JsonArray AsWorks(IEnumerable<JsonObject> scenes)
    {
        var rows = ListOf(scenes);
        foreach (var row in rows.OfType<JsonObject>())
        {
            row.Remove("movieFile");
            row.Remove("rootFolderPath");
            row.Remove("statistics");
        }

        return rows;
    }
}
