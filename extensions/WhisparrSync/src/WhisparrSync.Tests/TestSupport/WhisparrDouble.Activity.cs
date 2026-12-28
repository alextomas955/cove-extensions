using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;

namespace WhisparrSync.Tests.TestSupport;

internal sealed partial class WhisparrDouble
{
    // Only the ones this extension sends. Whisparr refuses a name it does not have.
    private static readonly HashSet<string> CommandNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "ManualImport", "MoviesSearch", "PerformersSearch", "RefreshPerformers", "RefreshStudios", "RescanMovie",
        "StudiosSearch",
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
                return Ok(ListOf(Commands));
            case "POST command":
                var command = sent.Json!.AsObject();
                return CommandNames.Contains(Text(command, "name")!)
                    ? Created(Run(command))
                    : Json(HttpStatusCode.BadRequest, $"\"Unknown command type: {Text(command, "name")}\"");
            case "GET queue":
                return Ok(Paged("GET queue", sent, Queue));
            case "GET history":
                return Ok(Paged("GET history", sent, HistoryFor(sent)));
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

    // Whisparr takes event types as numbers and answers their names.
    private JsonArray HistoryFor(SentRequest sent)
    {
        var scenes = sent.Query("movieIds")?.Split(',');
        var events = sent.Query("eventType")?.Split(',').Select(number => number switch
        {
            "3" => "downloadFolderImported",
            "4" => "downloadFailed",
            "9" => "downloadIgnored",
            "10" => "diskScanImported",
            _ => throw new InvalidOperationException($"No name is written down for event type {number}."),
        }).ToList();
        return ListOf(History.OfType<JsonObject>().Where(row =>
            scenes?.Contains(row["movieId"]!.ToString()) != false
            && events?.Contains(Text(row, "eventType")!) != false));
    }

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
            foreach (var file in body["files"]!.AsArray().OfType<JsonObject>())
            {
                var path = Text(file, "path")!;
                HoldsFile(
                    Scenes.Single(scene => Id(scene) == Number(file, "movieId")),
                    path,
                    OnThisMachine(path) is { } real && File.Exists(real) ? new FileInfo(real).Length : 0);
            }
        }

        SyncCatalogue(name, body);
        return row;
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
