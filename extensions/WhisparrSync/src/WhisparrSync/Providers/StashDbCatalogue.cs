using System.Globalization;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Providers;

// StashDB answers a rejected key with 200 and an `errors` member, so a status alone does not say
// whether a body carries a catalogue.
internal sealed class StashDbCatalogue : IProviderCatalogue
{
    private readonly ProviderExchange _exchange;
    private readonly ProviderEndpointPort _endpoints;
    private readonly ILogger _log;

    public StashDbCatalogue(
        HttpClient http,
        ProviderEndpointPort endpoints,
        ProviderPacer pacer,
        ILogger<StashDbCatalogue> log)
    {
        _exchange = new ProviderExchange(http, pacer, log, ProviderName);
        _endpoints = endpoints;
        _log = log;
    }

    // Not the bearer scheme. StashDB answers a bearer header with 200 and refuses it inside the
    // body, so the catalogue would read as always empty.
    internal const string ApiKeyHeader = "ApiKey";

    // StashDB requires an app other than Stash to name itself.
    private const string AppName = "WhisparrSync (Cove extension)";

    // The message of the error it refuses a key with inside a success.
    private const string NotAuthorized = "not authorized";

    // Where StashDB shows a scene, which is not where it serves its API.
    internal const string SiteBase = "https://stashdb.org";

    internal const string ProviderName = "StashDB";

    // The scene query's scope keys are the provider's own field spellings.
    private const string PerformerScopeKey = "performers";

    private const string StudioScopeKey = "studios";

    private const int PerformerLookupPageSize = 25;

    private const string CountQuery = """
        query MissingCount($input: SceneQueryInput!) {
          queryScenes(input: $input) { count }
        }
        """;

    private const string SceneIdsQuery = """
        query EntitySceneIds($input: SceneQueryInput!) {
          queryScenes(input: $input) { scenes { id } }
        }
        """;

    private const string StudioByNameQuery = """
        query FindStudioByName($name: String!) {
          findStudio(name: $name) { id name }
        }
        """;

    // There is no exact find-by-name for a performer, so the exact match is made here.
    private const string PerformersQuery = """
        query QueryPerformers($input: PerformerQueryInput!) {
          queryPerformers(input: $input) { count performers { id name } }
        }
        """;

    // Both are NON_NULL on the provider's own input, so both are always sent.
    private const string SortByDate = "DATE";
    private const string DescendingFirst = "DESC";

    string IProviderCatalogue.ProviderName => ProviderName;

    public string? SceneAddress(string providerSceneId)
        => string.IsNullOrWhiteSpace(providerSceneId)
            ? null
            : $"{SiteBase}/scenes/{Uri.EscapeDataString(providerSceneId)}";

    public async Task<int?> ReadCatalogueSizeAsync(
        ProviderCatalogueRequest request, CancellationToken ct)
        => (await CountScenesAsync(request.Kind, [request.ProviderEntityId], ct).ConfigureAwait(false))?.Scenes;

    // StashDB counts a scene of several of the entities once.
    public async Task<ProviderSceneCount?> CountScenesAsync(
        WhisparrEntityKind kind, IReadOnlyList<string> providerEntityIds, CancellationToken ct)
    {
        var answered = await AskAsync(CountQuery, Scope(kind, providerEntityIds, page: 1, pageSize: 1), ct)
            .ConfigureAwait(false);
        return answered.Body is { } data
            && data.TryGetProperty("queryScenes", out var result)
            && ProviderLookup.Number(result, "count") is { } scenes
                ? new ProviderSceneCount(scenes, providerEntityIds)
                : null;
    }

    public int ScenesPerPage => 100;

    public Task<ReadScenePage?> OpenScenesAsync(ProviderCatalogueRequest request, CancellationToken ct)
        => Task.FromResult<ReadScenePage?>((page, pageCt) => ReadScenePageAsync(request, page, pageCt));

    private async Task<IReadOnlyList<string>?> ReadScenePageAsync(
        ProviderCatalogueRequest request, int page, CancellationToken ct)
    {
        var answered = await AskAsync(
                SceneIdsQuery, Scope(request.Kind, [request.ProviderEntityId], page, ScenesPerPage), ct)
            .ConfigureAwait(false);
        return answered.Body is { } data
            && data.TryGetProperty("queryScenes", out var result)
                ? ProviderLookup.Ids(result, "scenes")
                : null;
    }

    // StashDB finds a studio by its exact name. A performer's search result is filtered here, and
    // several exact matches are ambiguous.
    public async Task<ProviderIdentityLookup> LookUpByNameAsync(
        WhisparrEntityKind kind, string name, IReadOnlyList<string> aliases, CancellationToken ct)
        => await ProviderLookup.FirstDecidedAsync(
            name,
            aliases,
            candidate => kind == WhisparrEntityKind.Performer
                ? PerformerByNameAsync(candidate, ct)
                : StudioByNameAsync(candidate, ct)).ConfigureAwait(false);

    // Well under the size an answer is read to: a popular scene has hundreds of fingerprints.
    public int ScenesPerFingerprintRead => 40;

    // One field for each scene, because the query that takes a list of them is younger and not every
    // server has it. A scene it does not know is answered as null and with no error.
    public async Task<IReadOnlyList<SceneFingerprint>?> ReadFingerprintsAsync(
        IReadOnlyList<string> providerSceneIds, CancellationToken ct)
    {
        var variables = new JsonObject();
        var declared = new List<string>();
        var fields = new StringBuilder();
        for (var at = 0; at < providerSceneIds.Count; at++)
        {
            variables[$"id{at}"] = providerSceneIds[at];
            declared.Add($"$id{at}: ID!");
            fields.Append(CultureInfo.InvariantCulture, $"  s{at}: findScene(id: $id{at}) {{ ...Hashes }}\n");
        }

        var query = $"query MissingFingerprints({string.Join(", ", declared)}) {{\n{fields}}}\n"
            + "fragment Hashes on Scene { fingerprints { hash algorithm duration } }";
        var answered = await AskAsync(query, variables, ct).ConfigureAwait(false);
        return answered.Body is { } data
            ? [.. providerSceneIds.SelectMany((id, at) => data.TryGetProperty($"s{at}", out var scene)
                ? ProviderLookup.Fingerprints(id, scene, "fingerprints", "algorithm")
                : [])]
            : null;
    }

    // A studio counts its own scenes, not those of its child studios.
    private static JsonObject Scope(
        WhisparrEntityKind kind, IReadOnlyList<string> providerEntityIds, int page, int pageSize)
        => new()
        {
            ["input"] = new JsonObject
            {
                ["page"] = page,
                ["per_page"] = pageSize,
                ["sort"] = SortByDate,
                ["direction"] = DescendingFirst,
                [ScopeKeyFor(kind)] = Criterion(providerEntityIds),
            },
        };

    private static JsonObject Criterion(IReadOnlyList<string> values)
        => new()
        {
            ["value"] = new JsonArray([.. values.Select(value => JsonValue.Create(value))]),
            ["modifier"] = "INCLUDES",
        };

    private static string ScopeKeyFor(WhisparrEntityKind kind)
        => kind == WhisparrEntityKind.Performer ? PerformerScopeKey : StudioScopeKey;

    private async Task<ProviderIdentityLookup> StudioByNameAsync(string name, CancellationToken ct)
    {
        var answered = await AskAsync(StudioByNameQuery, new JsonObject { ["name"] = name }, ct)
            .ConfigureAwait(false);
        if (answered.Body is not { } data)
        {
            return ProviderIdentityLookup.NotFoundOut(answered);
        }

        return data.TryGetProperty("findStudio", out var found)
            && found.ValueKind == JsonValueKind.Object
            && ProviderLookup.Text(found, "id") is { Length: > 0 } id
                ? ProviderIdentityLookup.Matched(id)
                : new ProviderIdentityLookup(ProviderLookupOutcome.Unmatched);
    }

    private async Task<ProviderIdentityLookup> PerformerByNameAsync(
        string name, CancellationToken ct)
    {
        var variables = new JsonObject
        {
            ["input"] = new JsonObject
            {
                ["name"] = name,
                ["page"] = 1,
                ["per_page"] = PerformerLookupPageSize,
            },
        };

        var answered = await AskAsync(PerformersQuery, variables, ct).ConfigureAwait(false);
        if (answered.Body is not { } data)
        {
            return ProviderIdentityLookup.NotFoundOut(answered);
        }

        if (!data.TryGetProperty("queryPerformers", out var result)
            || result.ValueKind != JsonValueKind.Object
            || !result.TryGetProperty("performers", out var rows)
            || rows.ValueKind != JsonValueKind.Array)
        {
            return new ProviderIdentityLookup(ProviderLookupOutcome.Unmatched);
        }

        return ProviderLookup.ExactMatch(rows, name, row => ProviderLookup.Text(row, "id"))
            ?? new ProviderIdentityLookup(ProviderLookupOutcome.Unmatched);
    }

    // No body where no catalogue arrived: no whole answer, a status that is not a success, or a
    // body carrying the provider's own errors.
    private Task<ProviderSend> AskAsync(string query, JsonObject variables, CancellationToken ct)
    {
        if (_endpoints.Resolve(MetadataSource.StashDb) is not { } resolved)
        {
            return Task.FromResult(ProviderSend.Nothing);
        }

        var body = new JsonObject { ["query"] = query, ["variables"] = variables }.ToJsonString();

        return _exchange.AskAsync(
            resolved.MaxRequestsPerMinute, () => Compose(resolved, body), Read, ct);
    }

    // The endpoint is read per request, so a change in Cove's settings is in force on the next one.
    private static HttpRequestMessage Compose(ResolvedProvider resolved, string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, resolved.IdentityEndpoint)
        {
            Content = new StringContent(body, Encoding.UTF8, MediaTypeNames.Application.Json),
        };
        request.Headers.Add(ApiKeyHeader, resolved.ApiKey);
        request.Headers.UserAgent.ParseAdd(AppName);
        return request;
    }

    private ProviderSend Read(JsonElement root)
    {
        if (root.TryGetProperty("errors", out var errors)
            && errors.ValueKind == JsonValueKind.Array
            && errors.GetArrayLength() > 0)
        {
            WhisparrSyncLog.ProviderRefusedTheQuery(_log, ProviderName);
            return errors.EnumerateArray().Any(
                error => ProviderLookup.Text(error, "message") == NotAuthorized)
                    ? ProviderSend.KeyRefused
                    : ProviderSend.Refused;
        }

        return root.TryGetProperty("data", out var data)
            && data.ValueKind == JsonValueKind.Object
                ? ProviderSend.Carrying(data.Clone())
                : ProviderSend.Nothing;
    }
}
