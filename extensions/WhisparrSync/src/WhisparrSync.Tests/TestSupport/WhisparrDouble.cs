using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Pipelines;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Web;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>One request that left the product, as it was sent.</summary>
internal sealed record SentRequest(HttpMethod Method, Uri Address, string? Body, string? ApiKey)
{
    /// <summary>The path below Whisparr's API prefix, or the whole path for any other address.</summary>
    public string Route { get; } = Below(Uri.UnescapeDataString(Address.AbsolutePath));

    public JsonNode? Json => string.IsNullOrEmpty(Body) ? null : JsonNode.Parse(Body);

    public bool Is(HttpMethod method, string route) => Method == method && Route == route;

    public string? Query(string name) => HttpUtility.ParseQueryString(Address.Query)[name];

    public override string ToString() => $"{Method} {Route}";

    private static string Below(string path)
        => path.StartsWith(WhisparrDouble.ApiPrefix, StringComparison.Ordinal)
            ? path[WhisparrDouble.ApiPrefix.Length..]
            : path;
}

/// <summary>A scene Whisparr's own metadata names, whether or not it is in Whisparr.</summary>
internal sealed record KnownScene(
    string ForeignId, string Title, string Date, string? StudioId, IReadOnlyList<string> PerformerIds);

/// <summary>
/// A Whisparr that holds what it is told. It starts from the answers one real build gave, changes them
/// as each write asks, and records every request.
/// </summary>
/// <remarks>
/// Stands where the network does, so everything the product composes, bounds and retries runs. A
/// request it has no answer for is kept in <see cref="Unanswered"/>, because the product contains a
/// failed request and a case would otherwise read it as an instance that is down.
/// </remarks>
internal sealed class WhisparrDouble : HttpMessageHandler
{
    internal const string ApiPrefix = "/api/v5/";

    public const string Address = "http://whisparr:6969";

    public const string ApiKey = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";

    public const string RootFolder = "/config/library";

    private const string Recorded = "whisparr-v5-5.0.0.320-";

    // Read once for the whole run. Text and elements are safe to share between hosts, and nodes are not.
    private static readonly ConcurrentDictionary<(string Request, int? Status), string> Texts = new();

    private static readonly Lazy<IReadOnlyList<JsonElement>> Answers = new(() =>
        [.. new[] { "adds-of-held.json", "answers.json" }.SelectMany(recording => JsonDocument
            .Parse(ProbeFixtures.Read(Recorded + recording))
            .RootElement.GetProperty("answers").EnumerateArray())]);

    private readonly Lock _gate = new();
    private readonly List<SentRequest> _requests = [];
    private readonly List<string> _unanswered = [];
    private readonly Dictionary<string, string> _mounts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, KnownScene> _known = new(StringComparer.Ordinal);
    private int _minted;

    /// <summary>Awaited as each request arrives, before anything is answered.</summary>
    public Func<SentRequest, Task> Arriving { get; set; } = _ => Task.CompletedTask;

    /// <summary>Asked before the held state. A non-null answer is sent instead, and nothing changes.</summary>
    public Func<SentRequest, HttpResponseMessage?>? Answering { get; set; }

    /// <summary>
    /// Asked once the request has done its work here. A non-null answer is sent instead, as a proxy in
    /// front of the instance would, and a throw is a connection lost before the answer.
    /// </summary>
    public Func<SentRequest, HttpResponseMessage?>? AnsweringAfter { get; set; }

    /// <summary>Answers every request to another host, which is a metadata provider.</summary>
    public Func<SentRequest, HttpResponseMessage> Provider { get; set; }
        = _ => Json(HttpStatusCode.OK, """{"data":{"queryScenes":{"count":0}}}""");

    /// <summary>Whether a connection to this instance fails before any answer.</summary>
    public bool Unreachable { get; set; }

    public JsonObject SystemStatus { get; } = Parsed("system-status").AsObject();

    public JsonObject MetadataSource { get; } = Captured("PUT config/metadatasource").AsObject();

    public JsonObject Naming { get; private set; } = Parsed("naming").AsObject();

    public JsonObject MediaManagement { get; private set; } = Parsed("media-management").AsObject();

    public JsonObject HostSettings { get; } = Captured("GET config/host").AsObject();

    public JsonArray RootFolders { get; } = Captured("GET rootfolder").AsArray();

    public JsonArray QualityProfiles { get; } = Captured("GET qualityprofile").AsArray();

    public JsonArray Health { get; } = [];

    public JsonArray Queue { get; } = [];

    public JsonArray History { get; } = [];

    public List<JsonObject> Studios { get; } = [];

    public List<JsonObject> Performers { get; } = [];

    public List<JsonObject> Scenes { get; } = [];

    public List<JsonObject> SceneFiles { get; } = [];

    public List<JsonObject> Exclusions { get; } = [];

    public List<JsonObject> Notifications { get; } = [];

    public List<JsonObject> Commands { get; } = [];

    /// <summary>Every request sent so far, to this instance or to a metadata provider.</summary>
    public IReadOnlyList<SentRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    public IReadOnlyList<string> Unanswered
    {
        get
        {
            lock (_gate)
            {
                return [.. _unanswered];
            }
        }
    }

    /// <summary>Every request that could change this instance.</summary>
    /// <remarks>Whisparr answers the list routes to a POST because their ids go in the body.</remarks>
    public IReadOnlyList<SentRequest> Writes
        => [.. Requests.Where(request => request.Method != HttpMethod.Get
            && request.Address.Host == new Uri(Address).Host
            && !request.Route.EndsWith("/list", StringComparison.Ordinal))];

    public void Forget()
    {
        lock (_gate)
        {
            _requests.Clear();
        }
    }

    /// <summary>Lets this instance see a folder of this machine at <paramref name="instancePath"/>.</summary>
    public void Mount(string instancePath, string folder) => _mounts[instancePath] = folder;

    /// <summary>Names a scene in the metadata this instance adds from.</summary>
    public KnownScene Knows(
        string foreignId, string? studioId = null, IReadOnlyList<string>? performerIds = null,
        string title = "Example Scene", string date = "2020-01-01")
        => _known[foreignId] = new KnownScene(foreignId, title, date, studioId, performerIds ?? []);

    /// <summary>
    /// Adds the scene to this instance, as an earlier add would have. What it names and this instance
    /// does not hold comes with it: the studio unmonitored, and each performer unmonitored and hidden.
    /// </summary>
    public JsonObject Holds(KnownScene scene, bool monitored = true)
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
        row["rootFolderPath"] = RootFolder;
        MoveTo(row, $"{RootFolder}/scenes/{scene.Title} [{scene.ForeignId}]");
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

    public JsonObject HoldsStudio(string foreignId, bool monitored = true)
        => HoldsEntity(Studios, "POST studio", foreignId, monitored);

    public JsonObject HoldsPerformer(string foreignId, bool monitored = true)
        => HoldsEntity(Performers, "POST performer", foreignId, monitored);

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

    public static HttpResponseMessage Json(HttpStatusCode status, string body)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>An answer whose connection is lost inside its body.</summary>
    public static HttpResponseMessage CutShort()
    {
        var body = new Pipe();
        body.Writer.Write("{"u8);
        body.Writer.Complete(new IOException("The connection was lost."));
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body.Reader.AsStream()) };
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var sent = new SentRequest(
            request.Method,
            request.RequestUri!,
            request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken),
            request.Headers.TryGetValues(WhisparrTransport.ApiKeyHeader, out var keys)
                ? string.Join(',', keys)
                : null);

        lock (_gate)
        {
            _requests.Add(sent);
        }

        await Arriving(sent);
        lock (_gate)
        {
            if (Unreachable)
            {
                throw new HttpRequestException("Nothing answers at this address.");
            }

            var own = Answering?.Invoke(sent)
                ?? (sent.Address.Host == new Uri(Address).Host ? Answer(sent) : Provider(sent));
            var answer = AnsweringAfter?.Invoke(sent) ?? own;
            answer.RequestMessage = request;
            return answer;
        }
    }

    private HttpResponseMessage Answer(SentRequest sent)
        => sent.ApiKey == ApiKey
            ? Settings(sent) ?? Entities(sent) ?? SceneRoutes(sent) ?? Activity(sent) ?? Unknown(sent)
            : new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("") };

    private HttpResponseMessage Unknown(SentRequest sent)
    {
        _unanswered.Add(sent.ToString());
        return NotFound();
    }

    private HttpResponseMessage? Settings(SentRequest sent)
    {
        switch (sent.ToString())
        {
            case "GET system/status":
                return Ok(SystemStatus);
            case "GET config/metadatasource":
                return Ok(MetadataSource);
            case "GET config/host":
                return Ok(HostSettings);
            case "GET config/naming":
                return Ok(Naming);
            case "PUT config/naming":
                Naming = sent.Json!.AsObject();
                return Accepted(Naming);
            case "GET config/mediamanagement":
                return Ok(MediaManagement);
            case "PUT config/mediamanagement":
                MediaManagement = sent.Json!.AsObject();
                return Accepted(MediaManagement);
            case "GET rootfolder":
                return Ok(RootFolders);
            case "GET qualityprofile":
                return Ok(QualityProfiles);
            case "GET health":
                return Ok(Health);
            case "GET queue/status":
                return Ok(QueueStatus());
            case "GET notification/schema":
                return Ok(new JsonArray(Parsed("notification-schema-webhook")));
            case "GET notification":
                return Ok(ListOf(Notifications));
            case "POST notification/test":
                return Json(HttpStatusCode.OK, "null");
            case "POST notification":
                return Created(Added(Notifications, sent.Json!.AsObject()));
            default:
                return sent.Method == HttpMethod.Put && IdUnder(sent, "notification") is { } id
                    ? Accepted(Replaced(Notifications, id, sent.Json!.AsObject()))
                    : null;
        }
    }

    private HttpResponseMessage? Entities(SentRequest sent)
        => EntityRoutes(sent, "studio", Studios, "studioIds", "RefreshStudios", "studioForeignId")
            ?? EntityRoutes(
                sent, "performer", Performers, "performerIds", "RefreshPerformers", "performerForeignIds");

    private HttpResponseMessage? EntityRoutes(
        SentRequest sent, string route, List<JsonObject> held, string ids, string refresh, string link)
    {
        if (sent.Is(HttpMethod.Post, route))
        {
            return AddEntity(sent.Json!.AsObject(), route, held, ids, refresh);
        }

        if (sent.Is(HttpMethod.Put, route + "/editor"))
        {
            return EditEntities(sent.Json!.AsObject(), held, ids);
        }

        if (sent.Is(HttpMethod.Post, route + "/list"))
        {
            return Ok(ListOf(held.Where(row => Names(sent, row))));
        }

        if (sent.Method != HttpMethod.Get || !sent.Route.StartsWith(route + "/", StringComparison.Ordinal))
        {
            return null;
        }

        var parts = sent.Route.Split('/');
        if (Find(held, parts[1]) is not { } named)
        {
            return NotFound();
        }

        return parts is [_, _, "works"]
            ? Ok(AsWorks(Scenes.Where(scene => Links(scene[link], parts[1]))))
            : Ok(named);
    }

    private HttpResponseMessage AddEntity(
        JsonObject body, string route, List<JsonObject> held, string ids, string refresh)
    {
        var foreignId = Text(body, "foreignId")!;
        var already = Find(held, foreignId);
        if (already is not null && Text(already, "visibility") == "visible")
        {
            return route == "studio"
                ? Created(already)
                : Json(HttpStatusCode.Conflict, Captured("POST performer", 409).ToJsonString());
        }

        var row = already ?? HoldsEntity(held, "POST " + route, foreignId, monitored: true);
        Apply(row, body);
        row["visibility"] = "visible";
        if (already is null || Flag(row, "monitored"))
        {
            Synced(refresh, ids, Id(row));
        }

        return Created(row);
    }

    private static HttpResponseMessage EditEntities(JsonObject body, List<JsonObject> held, string ids)
    {
        var asked = body[ids]!.AsArray().Select(id => id!.GetValue<int>()).ToList();
        var missing = asked.Find(id => held.TrueForAll(row => Id(row) != id));
        if (missing != 0)
        {
            return Json(
                HttpStatusCode.NotFound,
                Captured("PUT studio/editor", 404).ToJsonString().Replace("9999", Spelled(missing), StringComparison.Ordinal));
        }

        var changed = held.Where(row => asked.Contains(Id(row))).ToList();
        foreach (var row in changed)
        {
            Apply(row, body);
            if (Flag(row, "monitored"))
            {
                row["visibility"] = "visible";
            }
        }

        return Accepted(ListOf(changed));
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
        if (Find(Scenes, foreignId) is not null)
        {
            return Json(HttpStatusCode.BadRequest, ProbeFixtures.Read(Recorded + "scene-add-already-held.json"));
        }

        if (!_known.TryGetValue(foreignId, out var known))
        {
            return Json(HttpStatusCode.BadRequest, ProbeFixtures.Read(Recorded + "scene-add-unknown-identifier.json"));
        }

        if (GateOver(known) is not null)
        {
            return Json(HttpStatusCode.Conflict, Captured("POST movie", 409).ToJsonString());
        }

        var row = Holds(known);
        Apply(row, body);
        row["title"] = known.Title;
        MoveTo(row, Text(body, "path") ?? Text(row, "path")!);
        return Created(row);
    }

    private HttpResponseMessage? Activity(SentRequest sent)
    {
        switch (sent.ToString())
        {
            case "GET command":
                return Ok(ListOf(Commands));
            case "POST command":
                return Created(Run(sent.Json!.AsObject()));
            case "GET queue":
                return Ok(Paged("GET queue", sent, Queue));
            case "GET history":
                return Ok(Paged("GET history", sent, History));
            case "GET filesystem":
                return Ok(Listing(sent.Query("path")!));
            case "GET manualimport":
                return Ok(ReadFile(sent.Query("folder")!));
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

        if (IdUnder(sent, "command") is { } command)
        {
            return Commands.Find(row => Id(row) == command) is { } ran ? Ok(ran) : NotFound();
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

    // Finished as soon as it is sent, because the double has no work of its own to wait for. A case
    // about a command still running puts one in Commands itself.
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
                    Added(Exclusions, new JsonObject
                    {
                        ["foreignId"] = scene.ForeignId,
                        ["movieTitle"] = scene.Title,
                        ["type"] = "scene",
                        ["reason"] = gated,
                    });
                    continue;
                }

                Holds(scene, Flag(entity, "whisparrMonitorNewItems"));
            }
        }
    }

    private string? GateOver(KnownScene scene)
        => IsBefore(scene, Studios.Find(row => Text(row, "foreignId") == scene.StudioId))
            ? "studioAfterDate"
            : null;

    private static bool IsBefore(KnownScene scene, JsonObject? entity)
        => entity is not null
            && Text(entity, "afterDate") is { Length: >= 10 } gate
            && string.CompareOrdinal(scene.Date, gate[..10]) < 0;

    private JsonObject HoldsEntity(
        List<JsonObject> held, string captured, string foreignId, bool monitored)
    {
        var row = Find(held, foreignId) ?? Added(held, Captured(captured).AsObject());
        row["foreignId"] = foreignId;
        row["monitored"] = monitored;
        row["visibility"] = "visible";
        row["whisparrMonitorNewItems"] = true;
        return row;
    }

    // What an add or an edit states is kept, and what it leaves out stays as it was.
    private static void Apply(JsonObject row, JsonObject body)
    {
        foreach (var (name, value) in body)
        {
            if (value is not null && row.ContainsKey(name))
            {
                row[name] = value.DeepClone();
            }
        }

        if (Text(body, "afterDate") is { } gate)
        {
            row["afterDate"] = gate.Length >= 10 ? gate[..10] : null;
        }
    }

    private static void MoveTo(JsonObject scene, string path)
    {
        scene["path"] = path;
        scene["folderName"] = path;
    }

    private JsonObject QueueStatus()
    {
        var status = Captured("GET queue/status").AsObject();
        status["totalCount"] = Queue.Count;
        status["count"] = Queue.Count;
        return status;
    }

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

    // An absent folder answers as an empty one, with its parent beside it.
    private JsonObject Listing(string directory)
    {
        var folder = directory.TrimEnd('/');
        var files = OnThisMachine(folder) is { } real && Directory.Exists(real)
            ? new DirectoryInfo(real).GetFiles()
            : [];
        return new JsonObject
        {
            ["parent"] = folder[..(folder.LastIndexOf('/') + 1)],
            ["directories"] = new JsonArray(),
            ["files"] = new JsonArray([.. files.Select(file => (JsonNode)new JsonObject
            {
                ["type"] = "file",
                ["name"] = file.Name,
                ["path"] = folder + "/" + file.Name,
                ["extension"] = file.Extension,
                ["size"] = file.Length,
            })]),
        };
    }

    private JsonArray ReadFile(string path)
    {
        if (OnThisMachine(path) is not { } real || !File.Exists(real))
        {
            return [];
        }

        var row = Captured("GET manualimport").AsArray()[0]!.DeepClone().AsObject();
        row["path"] = path;
        row["relativePath"] = Path.GetFileName(path);
        row["name"] = Path.GetFileNameWithoutExtension(path);
        row["size"] = new FileInfo(real).Length;
        row.Remove("movie");
        return [row];
    }

    private string? OnThisMachine(string instancePath)
        => _mounts
            .Where(mount => instancePath == mount.Key
                || instancePath.StartsWith(mount.Key + "/", StringComparison.Ordinal))
            .Select(mount => mount.Value + instancePath[mount.Key.Length..])
            .FirstOrDefault();

    private JsonObject Added(List<JsonObject> held, JsonObject row)
    {
        row["id"] = Next();
        held.Add(row);
        return row;
    }

    private static JsonObject Replaced(List<JsonObject> held, int id, JsonObject row)
    {
        row["id"] = id;
        held[held.FindIndex(old => Id(old) == id)] = row;
        return row;
    }

    private int Next() => ++_minted;

    private static JsonNode Captured(string request, int? status = null)
        => JsonNode.Parse(Texts.GetOrAdd((request, status), asked => Recording(asked.Request, asked.Status)))!;

    // The last recorded answer that carries something, because an instance answers an empty list
    // until it holds a row.
    private static string Recording(string request, int? status)
    {
        var parts = request.Split(' ');
        var route = new Regex($"^{parts[0]} {ApiPrefix}{Regex.Escape(parts[1])}(/[0-9a-f-]+)?([?]|$)");
        return Answers.Value
            .Where(answer => route.IsMatch(answer.GetProperty("request").GetString()!)
                && (status is null
                    ? answer.GetProperty("status").GetInt32() is >= 200 and < 300
                    : answer.GetProperty("status").GetInt32() == status))
            .Select(answer => answer.GetProperty("response"))
            .Last(response => response.ValueKind != JsonValueKind.Array || response.GetArrayLength() > 0)
            .GetRawText();
    }

    private static JsonNode Parsed(string fixture)
        => JsonNode.Parse(Texts.GetOrAdd((fixture, null), asked => ProbeFixtures.Read(Recorded + asked.Request + ".json")))!;

    private static bool Names(SentRequest sent, JsonObject row)
        => sent.Json!.AsArray().Any(id => id!.GetValue<string>() == Text(row, "foreignId"));

    private static bool Links(JsonNode? link, string foreignId)
        => link is JsonArray several
            ? several.Any(one => one!.GetValue<string>() == foreignId)
            : link?.GetValue<string>() == foreignId;

    private static JsonObject? Find(List<JsonObject> held, string foreignId)
        => held.Find(row => Text(row, "foreignId") == foreignId);

    private static int? IdUnder(SentRequest sent, string route)
        => sent.Route.StartsWith(route + "/", StringComparison.Ordinal)
            && int.TryParse(sent.Route.AsSpan(route.Length + 1), CultureInfo.InvariantCulture, out var id)
                ? id
                : null;

    private static int Id(JsonObject row) => Number(row, "id");

    private static int Number(JsonObject row, string name) => row[name]!.GetValue<int>();

    private static string? Text(JsonObject row, string name) => row[name]?.GetValue<string>();

    private static bool Flag(JsonObject row, string name) => row[name]!.GetValue<bool>();

    private static string Spelled(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static JsonArray ListOf(IEnumerable<JsonObject> rows)
        => new([.. rows.Select(row => row.DeepClone())]);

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

    private static HttpResponseMessage NotFound()
        => Json(HttpStatusCode.NotFound, Captured("GET movie", 404).ToJsonString());

    private static HttpResponseMessage Ok(JsonNode body) => Json(HttpStatusCode.OK, body.ToJsonString());

    private static HttpResponseMessage Created(JsonNode body)
        => Json(HttpStatusCode.Created, body.ToJsonString());

    private static HttpResponseMessage Accepted(JsonNode body)
        => Json(HttpStatusCode.Accepted, body.ToJsonString());
}
