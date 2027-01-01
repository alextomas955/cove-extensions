using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;

namespace WhisparrSync.Tests.TestSupport;

internal sealed partial class WhisparrDouble
{
    // Only the ones this extension sends. Whisparr refuses a name it does not have.
    private static readonly HashSet<string> CommandNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "ManualImport", "MoviesSearch", "PerformersSearch", "RefreshMonitoredDownloads", "RefreshPerformers",
        "RefreshStudios", "RescanMovie", "StudiosSearch",
    };

    public JsonArray Queue { get; } = [];

    public JsonArray History { get; } = [];

    public List<JsonObject> Exclusions { get; } = [];

    public List<JsonObject> Commands { get; } = [];

    /// <summary>
    /// Puts a scene on the exclusion list. Whisparr gives the reason "manual" to an entry the user
    /// made, and names the release date in the ones it makes itself.
    /// </summary>
    public JsonObject Excludes(string foreignId, string reason = "manual")
        => Added(Exclusions, new JsonObject
        {
            ["foreignId"] = foreignId,
            ["movieTitle"] = _known.GetValueOrDefault(foreignId)?.Title ?? "Example Scene",
            ["type"] = "scene",
            ["reason"] = reason,
        });

    public static JsonObject Blocked(int sceneId, string reason)
        => new()
        {
            ["movieId"] = sceneId,
            ["status"] = "completed",
            ["trackedDownloadStatus"] = "warning",
            ["trackedDownloadState"] = "importBlocked",
            ["statusMessages"] = new JsonArray(
                new JsonObject { ["title"] = "scene.mkv", ["messages"] = new JsonArray(reason) }),
        };

    /// <summary>Has Whisparr answer the rows of every scene, as it does for a filter it does not know.</summary>
    public bool IgnoresTheSceneOfAQueueRequest { get; set; }

    /// <param name="sceneId">Null is a download Whisparr found no scene for.</param>
    public JsonObject Queues(int? sceneId, string status, string state, int left)
    {
        var row = new JsonObject
        {
            ["id"] = Next(),
            ["status"] = status,
            ["trackedDownloadStatus"] = "ok",
            ["trackedDownloadState"] = state,
            ["size"] = 1000,
            ["sizeleft"] = left,
        };
        if (sceneId is not null)
        {
            row["movieId"] = sceneId;
        }

        Queue.Add(row);
        return row;
    }

    public JsonObject HoldsCommand(string name, string ids, int id, string status)
    {
        var row = Run(new JsonObject { ["name"] = name, [ids] = new JsonArray(id) });
        row["status"] = status;
        return row;
    }

    private HttpResponseMessage? Activity(SentRequest sent)
    {
        switch (sent.ToString())
        {
            case "GET command":
                var listed = Ok(ListOf(Commands));
                _ownRefreshes.ForEach(refresh => refresh.Goes());
                return listed;
            case "POST command":
                var command = sent.Json!.AsObject();
                return CommandNames.Contains(Text(command, "name")!)
                    ? Created(Run(command))
                    : Json(HttpStatusCode.BadRequest, $"\"Unknown command type: {Text(command, "name")}\"");
            case "GET queue":
                return Ok(Paged("GET queue", sent, QueueFor(sent)));
            case "GET history":
                return Ok(Paged("GET history", sent, ListOf(History.OfType<JsonObject>().Where(row =>
                    (sent.Query("downloadId") is not { } named || Text(row, "downloadId") == named)
                    && (sent.Query("eventType") is not "1" || Text(row, "eventType") == "grabbed")))));
            case "GET history/movie":
                return Ok(OfTheSceneNamed(sent, History));
            case "GET exclusions":
                return Ok(ListOf(Exclusions.Where(row =>
                    sent.Query("stashId") is not { } named || Text(row, "foreignId") == named)));
            case "POST exclusions":
                var added = sent.Json!.AsObject();
                if (Find(Exclusions, Text(added, "foreignId")!) is not null)
                {
                    return Json(HttpStatusCode.BadRequest, Captured("POST exclusions", 400).ToJsonString());
                }

                added["reason"] = "manual";
                return Created(Added(Exclusions, added));
        }

        if (IdUnder(sent, "command") is { } started)
        {
            return Commands.Find(row => Id(row) == started) is { } ran ? Ok(ran) : NotFound();
        }

        if (IdUnder(sent, "exclusions") is not { } id)
        {
            return null;
        }

        if (Exclusions.TrueForAll(row => Id(row) != id))
        {
            return Json(HttpStatusCode.NotFound, Captured("DELETE exclusions", 404).ToJsonString());
        }

        if (sent.Method == HttpMethod.Put)
        {
            return Accepted(Replaced(Exclusions, id, sent.Json!.AsObject()));
        }

        Exclusions.RemoveAll(row => Id(row) == id);
        return Json(HttpStatusCode.OK, "null");
    }

    private HttpResponseMessage? Downloading(SentRequest sent)
        => sent.ToString() switch
        {
            "GET queue/details" => Ok(IgnoresTheSceneOfAQueueRequest || sent.Query("movieId") is null
                ? Queue.DeepClone()
                : OfTheSceneNamed(sent, Queue)),
            _ when sent.Method == HttpMethod.Delete && IdUnder(sent, "queue") is { } id
                => Queue.RemoveAll(row => Id(row!.AsObject()) == id) > 0 ? Ok(new JsonObject()) : NotFound(),
            _ => null,
        };

    // The history that answers in pages takes no scene. As in Whisparr, a query value that a route does not
    // know changes nothing and is no error.
    private static JsonArray OfTheSceneNamed(SentRequest sent, JsonArray rows)
        => RowsOf(rows, row => row["movieId"]?.ToString() == sent.Query("movieId"));

    private static JsonArray RowsOf(JsonArray rows, Func<JsonObject, bool> taken)
        => ListOf(rows.OfType<JsonObject>().Where(taken));

    // Finished as soon as it is sent. A case about a command still running puts one in Commands
    // itself.
    private JsonObject Run(JsonObject body)
    {
        var name = Text(body, "name")!;
        var row = Captured("GET command").AsObject();
        row["id"] = Next();
        row["name"] = name;
        row["commandName"] = name;
        row["body"] = body.DeepClone();
        row["status"] = "completed";
        row["result"] = "successful";
        Commands.Add(row);

        if (name == "ManualImport")
        {
            ImportsFiles(body, row);
        }

        if (name == "RescanMovie" && ReadsFoldersWhenAsked)
        {
            // Without an id, Whisparr reads the folder of every scene.
            foreach (var scene in Scenes.Where(scene =>
                body["movieId"] is null || Id(scene) == Number(body, "movieId")).ToList())
            {
                ReadsFolderOf(scene);
            }
        }

        SyncCatalogue(name, body);
        return row;
    }

    private void ImportsFiles(JsonObject body, JsonObject row)
    {
        foreach (var file in body["files"]!.AsArray().OfType<JsonObject>())
        {
            var path = Text(file, "path")!;
            var scene = Scenes.Single(scene => Id(scene) == Number(file, "movieId"));
            var size = OnThisMachine(path) is { } real && File.Exists(real) ? new FileInfo(real).Length : 0;
            if (ReadsBeforeAnImportBegins is { } readsBefore)
            {
                row["status"] = "queued";
                _ownRefreshes.Add(new OwnRefresh(row, scene, Text(scene, "path"), readsBefore, Import));
            }
            else
            {
                Import();
            }

            void Import()
            {
                if (!FailsImports)
                {
                    Records(scene, path, size);
                    TakesOffTheQueue(Text(file, "downloadId"));
                }
            }
        }
    }

    // Whisparr copies a file that it imports from outside the folder of its scene, and the copy takes the place
    // of what it recorded. For a file in that folder it records one more, beside those of other names.
    private void Records(JsonObject scene, string path, long size)
    {
        var folder = Text(scene, "path")!.TrimEnd('/');
        if (path[..path.LastIndexOf('/')] == folder)
        {
            var others = SceneFiles
                .Where(file => Number(file, "movieId") == Id(scene) && Text(file, "path") != path).ToList();
            HoldsFile(scene, path, size);
            SceneFiles.AddRange(others);
            return;
        }

        if (OnThisMachine(path) is { } real && File.Exists(real))
        {
            path = folder + path[path.LastIndexOf('/')..];
            Directory.CreateDirectory(OnThisMachine(folder)!);
            File.Copy(real, OnThisMachine(path)!);
        }

        HoldsFile(scene, path, size);
    }

    private readonly List<OwnRefresh> _ownRefreshes = [];

    /// <summary>
    /// How often the command list is read before the refresh of a new scene begins. It ends after one
    /// more read.
    /// </summary>
    public int ReadsBeforeARefreshBegins { get; set; }

    /// <summary>
    /// How often the command list is read before an import begins. It ends after one more read, and Whisparr
    /// then saves the whole scene as it was when the import began. A change to the scene in between saves it
    /// last, so the scene keeps the change and has no file. Null is an import that is over at once.
    /// </summary>
    public int? ReadsBeforeAnImportBegins { get; set; }

    /// <summary>Whether Whisparr does a rescan it accepted. One that is busy has not begun it yet.</summary>
    public bool ReadsFoldersWhenAsked { get; set; } = true;

    /// <summary>Has each import end with no file recorded. Whisparr calls such a command completed too.</summary>
    public bool FailsImports { get; set; }

    public void FinishRefreshes()
    {
        foreach (var refresh in _ownRefreshes)
        {
            refresh.Finish();
        }
    }

    // Whisparr refreshes each new scene by itself, after its answer to the add. command is null where the
    // refresh has none of its own.
    private void RefreshesItself(JsonObject scene, bool foldersAreMadeByCove, JsonObject? command)
    {
        _ownRefreshes.Add(new OwnRefresh(
            command,
            scene,
            foldersAreMadeByCove || !Text(Naming, "sceneFolderFormat")!.Contains("{Scene Performers}", StringComparison.Ordinal)
                ? null
                : Text(scene, "path") + " - Example Performer",
            ReadsBeforeARefreshBegins));
    }

    // Where the folder changes, Whisparr saves the whole scene as it was when the refresh began.
    private sealed class OwnRefresh
    {
        private readonly JsonObject? _command;
        private readonly JsonObject _scene;
        private readonly string? _folder;
        private readonly Action? _saved;
        private int _readsBefore;
        private JsonObject? _copy;
        private bool _isOver;
        private bool _isUndone;

        public OwnRefresh(
            JsonObject? command, JsonObject scene, string? folder, int readsBefore, Action? saved = null)
        {
            _saved = saved;
            (_command, _scene, _folder, _readsBefore) = (command, scene, folder, readsBefore);
            BeginsWhereItIsTime();
        }

        public bool Goes()
        {
            if (_isOver)
            {
                return false;
            }

            if (_copy is null)
            {
                _readsBefore--;
                BeginsWhereItIsTime();
                return true;
            }

            _isOver = true;
            Says("completed");
            if (_isUndone)
            {
                return true;
            }

            if (_folder is not null)
            {
                foreach (var (name, value) in _copy)
                {
                    _scene[name] = value?.DeepClone();
                }

                MoveTo(_scene, _folder);
            }

            _scene.Remove("addOptions");
            _saved?.Invoke();
            return true;
        }

        public void IsChangedMeanwhile(JsonObject scene)
            => _isUndone |= _saved is not null && _copy is not null && !_isOver && scene == _scene;

        public void Finish()
        {
            var goes = true;
            while (goes)
            {
                goes = Goes();
            }
        }

        private void BeginsWhereItIsTime()
        {
            if (_readsBefore == 0)
            {
                Says("started");
                _copy = _scene.DeepClone().AsObject();
            }
        }

        private void Says(string status)
        {
            if (_command is not null)
            {
                _command["status"] = status;
            }
        }
    }

    private void Synced(string refresh, string ids, int id)
        => Run(new JsonObject { ["name"] = refresh, [ids] = new JsonArray(id) });

    private static JsonObject Paged(string captured, SentRequest sent, JsonArray rows)
    {
        var page = int.Parse(sent.Query("page") ?? "1", CultureInfo.InvariantCulture);
        var size = int.Parse(sent.Query("pageSize") ?? "20", CultureInfo.InvariantCulture);
        var answer = Captured(captured).AsObject();
        answer["page"] = page;
        answer["pageSize"] = size;
        answer["totalRecords"] = rows.Count;
        answer["records"] = ListOf(rows.OfType<JsonObject>().Skip((page - 1) * size).Take(size));
        return answer;
    }
}
