using System.Net;
using System.Text.Json.Nodes;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>A scene Whisparr's own metadata names, whether or not it is in Whisparr.</summary>
internal sealed record KnownScene(
    string ForeignId, string Title, string Date, string? StudioId, IReadOnlyList<string> PerformerIds);

// Scenes, their files, and the metadata this instance adds them from.
internal sealed partial class WhisparrDouble
{
    private readonly Dictionary<string, KnownScene> _known = new(StringComparer.Ordinal);

    public List<JsonObject> Scenes { get; } = [];

    public List<JsonObject> SceneFiles { get; } = [];

    /// <summary>Names a scene in the metadata this instance adds from.</summary>
    public KnownScene Knows(
        string foreignId, string? studioId = null, IReadOnlyList<string>? performerIds = null,
        string title = "Example Scene", string date = "2020-01-01")
        => _known[foreignId] = new KnownScene(foreignId, title, date, studioId, performerIds ?? []);

    /// <summary>
    /// Adds the scene to this instance, as an earlier add would have. What it names and this instance
    /// does not hold comes with it: the studio unmonitored, and each performer unmonitored and hidden.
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

    /// <summary>The row of a scene this instance holds.</summary>
    public JsonObject SceneRow(string foreignId) => Scenes.Single(row => Text(row, "foreignId") == foreignId);

    /// <summary>Records a file against a held scene in place of the one it had, as an import would.</summary>
    public JsonObject HoldsFile(JsonObject scene, string path, long size)
    {
        var folder = Text(scene, "path") + "/";
        var file = Captured("GET moviefile").AsArray()[0]!.DeepClone().AsObject();
        file["id"] = Next();
        file["movieId"] = Id(scene);
        file["path"] = path;
        file["relativePath"] = path.StartsWith(folder, StringComparison.Ordinal) ? path[folder.Length..] : path;
        file["size"] = size;
        SceneFiles.RemoveAll(old => Number(old, "movieId") == Id(scene));
        SceneFiles.Add(file);
        scene["hasFile"] = true;
        scene["movieFile"] = file.DeepClone();
        scene["movieFileId"] = Id(file);
        scene["sizeOnDisk"] = size;
        return file;
    }

    private HttpResponseMessage? SceneRoutes(SentRequest sent)
    {
        switch (sent.ToString())
        {
            case "GET movie" when sent.Query("stashId") is { } foreignId:
                return Ok(ListOf(Scenes.Where(scene => Text(scene, "foreignId") == foreignId)));
            case "POST movie":
                return AddScene(sent.Json!.AsObject());
            case "POST movie/list":
                return Ok(ListOf(Scenes.Where(scene => Names(sent, scene))));
            case "GET moviefile":
                return Ok(ListOf(SceneFiles.Where(file => Spelled(Number(file, "movieId")) == sent.Query("movieId"))));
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
            return Ok(held);
        }

        if (sent.Method == HttpMethod.Put)
        {
            var body = sent.Json!.AsObject();
            Apply(held, body);
            MoveTo(held, Text(body, "path")!);
            return Accepted(held);
        }

        return Ok(held);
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

        if (wrong.Count > 0)
        {
            return BadRequest(wrong);
        }

        if (!_known.TryGetValue(foreignId, out var known))
        {
            return Json(HttpStatusCode.BadRequest, ProbeFixtures.Read(Recorded + "scene-add-unknown-identifier.json"));
        }

        // An add of an excluded scene is taken, and ends the exclusion. The first add of a scene that a
        // date leaves out excludes it.
        if (Exclusions.RemoveAll(row => Text(row, "foreignId") == foreignId) == 0 && GateOver(known) is { } gated)
        {
            Excludes(foreignId, gated);
            return Json(HttpStatusCode.Conflict, Captured("POST movie", 409).ToJsonString());
        }

        var row = Holds(known, rootFolder: Text(body, "rootFolderPath") ?? RootFolder);
        Apply(row, body);
        row["title"] = known.Title;
        MoveTo(row, Text(body, "path") ?? Text(row, "path")!);
        return Created(row);
    }

    // Whisparr adds the scenes its metadata lists for a monitored entity, wanted or not as the entity
    // says, and excludes each one older than the entity's date.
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
                if (GateOver(scene) is { } gated)
                {
                    Excludes(scene.ForeignId, gated);
                    continue;
                }

                var added = Holds(
                    scene, Flag(entity, "whisparrMonitorNewItems"), Text(entity, "rootFolderPath")!);
                added["qualityProfileId"] = Number(entity, "qualityProfileId");
            }
        }
    }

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
