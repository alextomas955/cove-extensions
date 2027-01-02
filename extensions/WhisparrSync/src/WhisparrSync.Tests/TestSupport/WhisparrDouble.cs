using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Pipelines;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>
/// A Whisparr that holds what it is told. It starts from the answers one real build gave, changes
/// them as each write asks, and records every request.
/// </summary>
/// <remarks>
/// Stands where the network does, so everything the extension composes, bounds and retries runs. A
/// request it has no answer for is kept in <see cref="Unanswered"/>, because a case would otherwise
/// read it as a Whisparr that is down.
/// </remarks>
internal sealed partial class WhisparrDouble : HttpMessageHandler
{
    internal const string ApiPrefix = "/api/v5/";

    public const string Address = "http://whisparr:6969";

    public const string ApiKey = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";

    public const string RootFolder = "/config/library";

    private const string Recorded = "whisparr-v5-5.0.0.320-";

    // Read once for the whole run. Text and elements are safe to share between hosts, and nodes are not.
    private static readonly ConcurrentDictionary<(string Request, int? Status), string> Texts = new();

    private static readonly Lazy<IReadOnlyList<JsonElement>> Answers = new(() =>
        [.. JsonDocument.Parse(ProbeFixtures.Read(Recorded + "answers.json"))
            .RootElement.GetProperty("answers").EnumerateArray()]);

    private readonly Lock _gate = new();
    private readonly List<SentRequest> _requests = [];
    private readonly List<string> _unanswered = [];
    private readonly List<HeldAnswer> _heldBack = [];
    private int _minted;

    /// <summary>Awaited as each request arrives, before anything is answered.</summary>
    public Func<SentRequest, Task> Arriving { get; set; } = _ => Task.CompletedTask;

    /// <summary>Asked before the held state. A non-null answer is sent instead, and nothing changes.</summary>
    public Func<SentRequest, HttpResponseMessage?>? Answering { get; set; }

    /// <summary>
    /// Asked once the request has done its work here. A non-null answer is sent instead, as a proxy
    /// in front of Whisparr would, and a throw is a connection lost before the answer.
    /// </summary>
    public Func<SentRequest, HttpResponseMessage?>? AnsweringAfter { get; set; }

    /// <summary>
    /// What a call to an address of a webhook answers. It reaches Cove, whichever address it names, unless a
    /// case puts something else there.
    /// </summary>
    public Func<HttpRequestMessage, Task<HttpResponseMessage>> Calling { get; set; }
        = _ => throw new InvalidOperationException("Cove has not started.");

    public bool Unreachable { get; set; }

    /// <summary>The key Whisparr takes. A user can have it make a new one.</summary>
    public string KeyInUse { get; set; } = ApiKey;

    /// <summary>Every request sent so far, to Whisparr or to a metadata provider.</summary>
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

    /// <summary>
    /// Every request that could change Whisparr. It answers the list routes to a POST too, because
    /// their ids go in the body.
    /// </summary>
    public IReadOnlyList<SentRequest> Writes
        => [.. Requests.Where(request => request.Method != HttpMethod.Get
            && request.Address.Host == new Uri(Address).Host
            && !request.Route.EndsWith("/list", StringComparison.Ordinal)
            && request.Route != "movie/bulk")];

    public void Forget()
    {
        lock (_gate)
        {
            _requests.Clear();
        }
    }

    /// <summary>
    /// Holds back the answer to the next request on <paramref name="route"/> until the case
    /// releases it. The request has done its work here by then. <see cref="Arriving"/> stops a
    /// request before that work.
    /// </summary>
    public HeldAnswer HoldBack(HttpMethod method, string route)
    {
        var held = new HeldAnswer(sent => sent.Is(method, route));
        lock (_gate)
        {
            _heldBack.Add(held);
        }

        return held;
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
            KeyIn(request),
            request.Headers.UserAgent.ToString());

        lock (_gate)
        {
            _requests.Add(sent);
        }

        await Arriving(sent);
        HttpResponseMessage answer;
        HeldAnswer? held;
        bool callsTheWebhook;
        lock (_gate)
        {
            if (Unreachable)
            {
                throw new HttpRequestException("Nothing answers at this address.");
            }

            var instead = Answering?.Invoke(sent);
            callsTheWebhook = instead is null && sent.Is(HttpMethod.Post, "notification/test");
            var own = instead ?? AnswerAt(sent);
            answer = AnsweringAfter?.Invoke(sent) ?? own;
            answer.RequestMessage = request;
            held = _heldBack.Find(one => one.Takes(sent));
        }

        if (callsTheWebhook)
        {
            using var call = TestEventFor(sent.Json!);
            (await Calling(call)).EnsureSuccessStatusCode();
        }

        if (held is not null)
        {
            await held.ReleasedAsync(cancellationToken);
        }

        // A connection gives no answer to a caller that has stopped, whatever was done for it.
        cancellationToken.ThrowIfCancellationRequested();
        return answer;
    }

    private static string? KeyIn(HttpRequestMessage request)
    {
        var header = request.RequestUri!.Host switch
        {
            StashDbHost => StashDbCatalogue.ApiKeyHeader,
            ThePornDbHost => "Authorization",
            _ => WhisparrTransport.ApiKeyHeader,
        };
        if (!request.Headers.TryGetValues(header, out var keys))
        {
            return null;
        }

        // Whisparr refuses a key with the name of a scheme in front of it, so only ThePornDB's is taken off.
        var key = string.Join(',', keys);
        return header == "Authorization" ? key.Replace("Bearer ", "", StringComparison.Ordinal) : key;
    }

    private HttpResponseMessage AnswerAt(SentRequest sent)
        => sent.Address.Host switch
        {
            StashDbHost => StashDb(sent),
            ThePornDbHost => ThePornDb(sent),
            _ when sent.Address.Host == new Uri(Address).Host => Answer(sent),
            _ => throw new HttpRequestException("Nothing answers at this address."),
        };

    private HttpResponseMessage Answer(SentRequest sent)
        => sent.ApiKey == KeyInUse
            ? Settings(sent) ?? Entities(sent) ?? SceneRoutes(sent) ?? Files(sent) ?? Activity(sent)
                ?? Downloading(sent) ?? ReleaseRoutes(sent) ?? Unknown(sent)
            : new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("") };

    private HttpResponseMessage Unknown(SentRequest sent)
    {
        _unanswered.Add(sent.ToString());
        return NotFound();
    }

    // What Whisparr answers about the profile and the root folder an add names. Nothing is added where
    // it answers any.
    private List<JsonNode> WrongIn(JsonObject body)
    {
        var wrong = new List<JsonNode>();
        var profile = body["qualityProfileId"]?.GetValue<int>() ?? 0;
        if (profile < 1)
        {
            wrong.AddRange(Parsed("studio-minimal-refusal").AsArray().Select(one => one!.DeepClone()));
        }
        else if (!QualityProfiles.OfType<JsonObject>().Any(row => Id(row) == profile))
        {
            wrong.Add(Refused(
                "QualityProfileExistsValidator", "Quality Profile Id", profile, "Quality Profile does not exist"));
        }

        // A scene that names its own folder is not asked for a root folder.
        if (string.IsNullOrEmpty(Text(body, "path"))
            && Text(body, "rootFolderPath") is { Length: > 0 } root
            && !RootFolders.OfType<JsonObject>().Any(row => Text(row, "path") == root.TrimEnd('/')))
        {
            var refused = Refused(
                "RootFolderExistsValidator", "Root Folder Path", root, $"Root folder '{root}' does not exist");
            refused["formattedMessagePlaceholderValues"]!["path"] = root;
            wrong.Add(refused);
        }

        return wrong;
    }

    private static JsonNode Refused(string rule, string named, JsonNode value, string said)
    {
        var refused = Captured("POST movie", 400)[0]!.DeepClone();
        var property = named.Replace(" ", "", StringComparison.Ordinal);
        refused["propertyName"] = property;
        refused["errorMessage"] = said;
        refused["attemptedValue"] = value.DeepClone();
        refused["errorCode"] = rule;
        refused["formattedMessagePlaceholderValues"] = new JsonObject
        {
            ["propertyName"] = named,
            ["propertyValue"] = value.DeepClone(),
            ["propertyPath"] = property,
        };
        return refused;
    }

    private static HttpResponseMessage BadRequest(IEnumerable<JsonNode> wrong)
        => Json(HttpStatusCode.BadRequest, new JsonArray([.. wrong]).ToJsonString());

    // What the body leaves out stays as it was.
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

    // The last recorded answer that carries something, because Whisparr answers an empty list until
    // it holds a row.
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

    private static JsonNode Parsed(string answer) => Fixture(Recorded + answer + ".json");

    private static JsonNode Fixture(string file)
        => JsonNode.Parse(Texts.GetOrAdd((file, null), asked => ProbeFixtures.Read(asked.Request)))!;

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

    private static HttpResponseMessage NotFound()
        => Json(HttpStatusCode.NotFound, Captured("GET movie", 404).ToJsonString());

    private static HttpResponseMessage Ok(JsonNode body) => Json(HttpStatusCode.OK, body.ToJsonString());

    private static HttpResponseMessage Created(JsonNode body)
        => Json(HttpStatusCode.Created, body.ToJsonString());

    private static HttpResponseMessage Accepted(JsonNode body)
        => Json(HttpStatusCode.Accepted, body.ToJsonString());
}
