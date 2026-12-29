using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using WhisparrSync.Contracts;

namespace WhisparrSync.Tests.TestSupport;

// StashDB and ThePornDB, which Cove asks beside Whisparr. Each finds what its recorded answers name,
// and what a case adds with ProvidersKnow.
internal sealed partial class WhisparrDouble
{
    private const string StashDbHost = "stashdb.org";

    private const string ThePornDbHost = "api.theporndb.net";

    private const string StashDbNames = "stashdb-2026-09-name-lookups.json";

    private const string ThePornDbNames = "theporndb-2026-09-name-lookups.json";

    // The rows ThePornDB lists on one page of a search.
    private const int ThePornDbPage = 30;

    private readonly List<(WhisparrEntityKind Kind, string Name, string Id)> _named = [];

    /// <summary>How many scenes each provider counts for whatever studio or performer it is asked for.</summary>
    public int ProviderSceneCount { get; set; }

    /// <summary>The identifiers each provider lists for whatever studio or performer it is asked for.</summary>
    public List<string> ProviderScenes { get; } = [];

    /// <summary>
    /// Scenes the providers list and Whisparr's own metadata does not name yet. They list each scene
    /// Whisparr knows too.
    /// </summary>
    public List<KnownScene> OnlyProvidersList { get; } = [];

    /// <summary>The scenes ThePornDB answers one by one, by identifier. It knows no other.</summary>
    public Dictionary<string, JsonObject> ThePornDbScenes { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The hashes both providers have for a scene, by identifier. They know no other scene. A length of
    /// null is one the provider does not state.
    /// </summary>
    public Dictionary<string, (string Algorithm, string Hash, int? Duration)[]> SceneHashes { get; }
        = new(StringComparer.Ordinal);

    /// <summary>Names a studio or a performer in both providers. A name can be given to several.</summary>
    public void ProvidersKnow(WhisparrEntityKind kind, string name, string id) => _named.Add((kind, name, id));

    // Asked of a key Cove does not hold, StashDB refuses inside a success and ThePornDB with a status.
    private HttpResponseMessage StashDb(SentRequest sent)
    {
        if (sent.ApiKey != ApiKey)
        {
            return Json(HttpStatusCode.OK, """{"errors":[{"message":"not authorized"}],"data":null}""");
        }

        var query = Text(sent.Json!.AsObject(), "query")!;
        var variables = sent.Json!["variables"]!;
        if (query.Contains("scenes { id }", StringComparison.Ordinal))
        {
            var input = variables["input"]!.AsObject();
            var listed = ScenesOf(input["performers"]?["value"]?[0]?.GetValue<string>());
            var size = Number(input, "per_page");
            return Data("queryScenes", new JsonObject
            {
                ["count"] = listed.Count,
                ["scenes"] = ListOf(listed.Skip((Number(input, "page") - 1) * size).Take(size)),
            });
        }

        if (query.Contains("queryScenes(", StringComparison.Ordinal))
        {
            return Data("queryScenes", new JsonObject { ["count"] = ProviderSceneCount });
        }

        if (query.Contains("MissingFingerprints(", StringComparison.Ordinal))
        {
            return Ok(new JsonObject
            {
                ["data"] = new JsonObject(Regex.Matches(query, @"(s\d+): findScene\(id: \$(id\d+)\)").Select(field
                    => KeyValuePair.Create<string, JsonNode?>(
                        field.Groups[1].Value,
                        HashesOf(variables[field.Groups[2].Value]!.GetValue<string>(), "fingerprints", "algorithm")))),
            });
        }

        if (query.Contains("queryPerformers(", StringComparison.Ordinal))
        {
            var input = variables["input"]!.AsObject();
            var rows = StashDbRows(WhisparrEntityKind.Performer)
                .Where(row => IsNamedLike(row, Text(input, "name")!)).ToList();
            return Data("queryPerformers", new JsonObject
            {
                ["count"] = rows.Count,
                ["performers"] = ListOf(rows.Take(Number(input, "per_page"))),
            });
        }

        return query.Contains("findStudio(", StringComparison.Ordinal)
            ? Data("findStudio", StashDbRows(WhisparrEntityKind.Studio)
                .FirstOrDefault(row => Text(row, "name") == variables["name"]!.GetValue<string>()))
            : Unknown(sent);
    }

    private JsonObject? HashesOf(string scene, string list, string algorithm)
        => SceneHashes.TryGetValue(scene, out var hashes)
            ? new JsonObject
            {
                [list] = ListOf(hashes.Select(one => new JsonObject
                {
                    ["hash"] = one.Hash,
                    [algorithm] = one.Algorithm,
                    ["duration"] = one.Duration,
                })),
            }
            : null;

    private static HttpResponseMessage Data(string member, JsonObject? answer)
        => Ok(new JsonObject { ["data"] = new JsonObject { [member] = answer?.DeepClone() } });

    private HttpResponseMessage ThePornDb(SentRequest sent)
    {
        if (sent.ApiKey != ApiKey)
        {
            return Json(HttpStatusCode.Unauthorized, """{"message":"Unauthenticated."}""");
        }

        var parts = sent.Route.TrimStart('/').Split('/');
        return (parts[0], parts.ElementAtOrDefault(1)) switch
        {
            ("scenes", null) => ThePornDbCount(sent),
            ("scenes", { } id) => ThePornDbRow(ThePornDbScenes.GetValueOrDefault(id) ?? HashesOf(id, "hashes", "type")),
            ("sites", { } id) => ThePornDbRow(
                ThePornDbRows(WhisparrEntityKind.Studio).FirstOrDefault(row => Text(row, "uuid") == id)),
            ("performers", { } id) => ThePornDbRow(
                ThePornDbRows(WhisparrEntityKind.Performer).FirstOrDefault(row => Text(row, "id") == id)),
            ("sites", null) => ThePornDbSearch(sent, WhisparrEntityKind.Studio),
            ("performers", null) => ThePornDbSearch(sent, WhisparrEntityKind.Performer),
            _ => Unknown(sent),
        };
    }

    // No answer about an unknown identifier is recorded, so its body is left empty.
    private static HttpResponseMessage ThePornDbRow(JsonObject? row)
        => row is null
            ? Json(HttpStatusCode.NotFound, "{}")
            : Ok(new JsonObject { ["data"] = row.DeepClone() });

    private List<JsonObject> ScenesOf(string? performerId)
        => [.. (ProviderScenes.Count > 0
                ? ProviderScenes
                : _known.Values.Concat(OnlyProvidersList)
                    .Where(scene => performerId is not null && scene.PerformerIds.Contains(performerId))
                    .Select(scene => scene.ForeignId))
            .Select(id => new JsonObject { ["id"] = id })];

    private HttpResponseMessage ThePornDbCount(SentRequest sent)
    {
        var page = Fixture("theporndb-2026-09-scenes-page.json")["response"]!.AsObject();
        var size = int.Parse(sent.Query("per_page")!, CultureInfo.InvariantCulture);
        if (size > 25)
        {
            return Json(
                HttpStatusCode.UnprocessableEntity,
                """{"message":"The per page field must not be greater than 25."}""");
        }

        if (size > 1)
        {
            var performer = ThePornDbRows(WhisparrEntityKind.Performer)
                .SingleOrDefault(row => Spelled(Number(row, "_id")) == sent.Query("performer_id"));
            var listed = ScenesOf(performer is null ? null : Text(performer, "id"));
            var asked = int.Parse(sent.Query("page")!, CultureInfo.InvariantCulture);
            page["data"] = ListOf(listed.Skip((asked - 1) * size).Take(size));
            page["meta"]!["last_page"] = Math.Max(1, (listed.Count + size - 1) / size);
            return Ok(page);
        }

        page["data"] = ListOf(page["data"]!.AsArray().OfType<JsonObject>().Take(Math.Min(size, ProviderSceneCount)));
        page["meta"]!["per_page"] = size;
        page["meta"]!["total"] = ProviderSceneCount;
        return Ok(page);
    }

    private HttpResponseMessage ThePornDbSearch(SentRequest sent, WhisparrEntityKind kind)
    {
        var rows = ThePornDbRows(kind).Where(row => IsNamedLike(row, sent.Query("q")!)).ToList();
        var page = int.Parse(sent.Query("page") ?? "1", CultureInfo.InvariantCulture);
        var answer = Case(ThePornDbNames, "sitesAbsent").AsObject();
        answer["data"] = ListOf(rows.Skip((page - 1) * ThePornDbPage).Take(ThePornDbPage));
        answer["meta"]!["current_page"] = page;
        answer["meta"]!["last_page"] = Math.Max(1, (rows.Count + ThePornDbPage - 1) / ThePornDbPage);
        answer["meta"]!["total"] = rows.Count;
        return Ok(answer);
    }

    private IEnumerable<JsonObject> StashDbRows(WhisparrEntityKind kind)
        => (kind == WhisparrEntityKind.Studio
                ? [Case(StashDbNames, "findStudioExact")["data"]!["findStudio"]!.AsObject()]
                : new[] { "performerExact", "performerDuplicate" }.SelectMany(named =>
                    Case(StashDbNames, named)["data"]!["queryPerformers"]!["performers"]!.AsArray().OfType<JsonObject>()))
            .Concat(_named.Where(one => one.Kind == kind)
                .Select(one => new JsonObject { ["id"] = one.Id, ["name"] = one.Name }));

    // A site is numbered under "id" and a performer under "_id". The other identifier of each is the
    // one Cove stores.
    private IEnumerable<JsonObject> ThePornDbRows(WhisparrEntityKind kind)
    {
        var (named, stored, number) = kind == WhisparrEntityKind.Studio
            ? (new[] { "sitesExact" }, "uuid", "id")
            : (["performersExact", "performersDuplicate"], "id", "_id");
        var recorded = named
            .SelectMany(one => Case(ThePornDbNames, one)["data"]!.AsArray().OfType<JsonObject>()).ToList();
        return recorded.Concat(_named.Where(one => one.Kind == kind).Select((one, at) =>
        {
            var row = recorded[0].DeepClone().AsObject();
            row["name"] = one.Name;
            row[stored] = one.Id;
            row[number] = 900_000 + at;
            return row;
        }));
    }

    // Both search on a part of the name.
    private static bool IsNamedLike(JsonObject row, string part)
        => Text(row, "name")!.Contains(part, StringComparison.OrdinalIgnoreCase);

    private static JsonNode Case(string recording, string named)
        => Fixture(recording)["cases"]![named]!["response"]!;
}
