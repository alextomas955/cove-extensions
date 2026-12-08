using System.Net.Mime;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Options;

namespace WhisparrSync.Providers;

// Every request is one POST to the configured endpoint, and no member takes a path, verb or query
// string from a caller. StashDB answers an authentication failure with 200 and an `errors` member,
// so a status alone does not say whether a body carries a catalogue.
internal sealed class StashDbCatalogue : IProviderCatalogue
{
    private readonly ProviderExchange _exchange;
    private readonly ProviderEndpointPort _endpoints;
    private readonly OptionsStore _options;
    private readonly ILogger _log;

    public StashDbCatalogue(
        HttpClient http,
        ProviderEndpointPort endpoints,
        OptionsStore options,
        ProviderPacer pacer,
        ILogger log)
    {
        _exchange = new ProviderExchange(http, pacer, log, ProviderName);
        _endpoints = endpoints;
        _options = options;
        _log = log;
    }

    // Not the bearer scheme. A bearer header is accepted, answered with 200 and refused inside the
    // body, so a client sending one reads as reaching a catalogue that is always empty.
    internal const string ApiKeyHeader = "ApiKey";

    // Where StashDB shows a scene to a reader, which is not where it serves its API.
    internal const string SiteBase = "https://stashdb.org";

    internal const string ProviderName = "StashDB";

    // The scene query's scope keys are the provider's own field spellings.
    private const string PerformerScopeKey = "performers";

    private const string TagScopeKey = "tags";

    private const string StudioScopeKey = "studios";

    // One page of a performer name search, which the exact match is then picked from.
    private const int PerformerLookupPageSize = 25;

    private const string CountQuery = """
        query MissingCount($input: SceneQueryInput!) {
          queryScenes(input: $input) { count }
        }
        """;

    private const string StudioByNameQuery = """
        query FindStudioByName($name: String!) {
          findStudio(name: $name) { id name }
        }
        """;

    // findTag answers null for a word that is an alias of a canonical tag, and reporting no
    // catalogue for a very common tag would be a false negative.
    private const string TagByNameQuery = """
        query FindTagOrAliasByName($name: String!) {
          findTagOrAlias(name: $name) { id name }
        }
        """;

    // There is no exact find-by-name for a performer, so the exact filter is this product's own.
    private const string PerformersQuery = """
        query QueryPerformers($input: PerformerQueryInput!) {
          queryPerformers(input: $input) { count performers { id name } }
        }
        """;

    // Both are NON_NULL on the provider's own input, so both are always sent.
    private const string SortByDate = "DATE";
    private const string DescendingFirst = "DESC";

    // Explicit, so the constant above keeps the name a caller reads it by.
    string IProviderCatalogue.ProviderName => ProviderName;

    // The site address, not the GraphQL one the catalogue is read from.
    public string? SceneAddress(string providerSceneId)
        => string.IsNullOrWhiteSpace(providerSceneId)
            ? null
            : $"{SiteBase}/scenes/{Uri.EscapeDataString(providerSceneId)}";

    public async Task<int?> ReadCatalogueSizeAsync(
        ProviderCatalogueRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var answered = await AskAsync(CountQuery, Scope(request), ct).ConfigureAwait(false);
        return answered is null || !answered.Value.TryGetProperty("queryScenes", out var result)
            ? null
            : Count(result);
    }

    // A studio and a tag are found exactly by the provider itself. A performer has no exact
    // find-by-name, so its search result is filtered here and several exact matches answer as
    // ambiguity rather than as whichever the provider returned first.
    public async Task<ProviderIdentityLookup> LookUpByNameAsync(
        WhisparrEntityKind kind, string name, IReadOnlyList<string> aliases, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(aliases);

        foreach (var candidate in ProviderLookup.Candidates(name, aliases))
        {
            var found = kind switch
            {
                WhisparrEntityKind.Performer => await PerformerByNameAsync(candidate, ct)
                    .ConfigureAwait(false),
                WhisparrEntityKind.Tag => await FoundByNameAsync(
                        TagByNameQuery, "findTagOrAlias", candidate, ct)
                    .ConfigureAwait(false),
                _ => await FoundByNameAsync(StudioByNameQuery, "findStudio", candidate, ct)
                    .ConfigureAwait(false),
            };

            // A candidate that did not reach the provider ends the walk. Asking under the next
            // alias would send again into the same failure and could answer an absence for it.
            if (!found.WasReached || found.IsAmbiguous || found.ProviderEntityId is not null)
            {
                return found;
            }
        }

        return ProviderIdentityLookup.Unmatched;
    }

    // A studio counts its own scenes, not its descendants'. One row is asked for because the answer
    // is the count beside the rows and never the rows themselves.
    internal static JsonObject ScopeFor(ProviderCatalogueRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new JsonObject
        {
            ["page"] = 1,
            ["per_page"] = 1,
            ["sort"] = SortByDate,
            ["direction"] = DescendingFirst,
            [ScopeKeyFor(request.Kind)] = Criterion(request.ProviderEntityId),
        };
    }

    private static JsonObject Scope(ProviderCatalogueRequest request)
        => new() { ["input"] = ScopeFor(request) };

    private static JsonObject Criterion(string value)
        => new() { ["value"] = new JsonArray(value), ["modifier"] = "INCLUDES" };

    private static string ScopeKeyFor(WhisparrEntityKind kind)
        => kind switch
        {
            WhisparrEntityKind.Performer => PerformerScopeKey,
            WhisparrEntityKind.Tag => TagScopeKey,
            _ => StudioScopeKey,
        };

    private static int Count(JsonElement result)
        => result.TryGetProperty("count", out var count) && count.ValueKind == JsonValueKind.Number
            ? count.GetInt32()
            : 0;

    private async Task<ProviderIdentityLookup> FoundByNameAsync(
        string query, string member, string name, CancellationToken ct)
    {
        var answered = await AskAsync(query, new JsonObject { ["name"] = name }, ct)
            .ConfigureAwait(false);
        if (answered is null)
        {
            return ProviderIdentityLookup.NotReached;
        }

        return answered.Value.TryGetProperty(member, out var found)
            && found.ValueKind == JsonValueKind.Object
            && ProviderLookup.Text(found, "id") is { Length: > 0 } id
                ? ProviderIdentityLookup.Matched(id)
                : ProviderIdentityLookup.Unmatched;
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
        if (answered is null)
        {
            return ProviderIdentityLookup.NotReached;
        }

        if (!answered.Value.TryGetProperty("queryPerformers", out var result)
            || !result.TryGetProperty("performers", out var rows)
            || rows.ValueKind != JsonValueKind.Array)
        {
            return ProviderIdentityLookup.Unmatched;
        }

        var matched = new List<string>();
        foreach (var row in rows.EnumerateArray())
        {
            if (string.Equals(ProviderLookup.Text(row, "name"), name, StringComparison.OrdinalIgnoreCase)
                && ProviderLookup.Text(row, "id") is { Length: > 0 } id)
            {
                matched.Add(id);
            }
        }

        return matched.Count switch
        {
            1 => ProviderIdentityLookup.Matched(matched[0]),
            > 1 => ProviderIdentityLookup.Ambiguous,
            _ => ProviderIdentityLookup.Unmatched,
        };
    }

    // Null where no catalogue arrived: no whole answer, a status that is not a success, or a body
    // carrying the provider's own errors. The provider answers an authentication failure with 200,
    // so the body is what decides.
    private async Task<JsonElement?> AskAsync(
        string query, JsonObject variables, CancellationToken ct)
    {
        var stored = await _options.LoadAsync(ct).ConfigureAwait(false);
        var resolved = _endpoints.Resolve(
            MetadataSource.StashDb, stored.MetadataProviderEndpoints);
        if (resolved is null)
        {
            return null;
        }

        var body = new JsonObject { ["query"] = query, ["variables"] = variables }.ToJsonString();

        var sent = await _exchange.AskAsync(
                resolved.MaxRequestsPerMinute,
                () => Compose(resolved, body),
                (response, answered) => response.IsSuccessStatusCode
                    ? Parse(answered)
                    : ProviderSend.From(response.StatusCode),
                ct)
            .ConfigureAwait(false);

        return sent.Body;
    }

    // The address is the configured endpoint read per request, so a source the host is reconfigured
    // to reaches this without the container being rebuilt.
    private static HttpRequestMessage Compose(ResolvedProvider resolved, string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, resolved.IdentityEndpoint)
        {
            Content = new StringContent(body, Encoding.UTF8, MediaTypeNames.Application.Json),
        };
        request.Headers.Add(ApiKeyHeader, resolved.ApiKey);
        return request;
    }

    private ProviderSend Parse(string answered)
    {
        JsonDocument parsed;
        try
        {
            parsed = JsonDocument.Parse(answered);
        }
        catch (JsonException)
        {
            WhisparrSyncLog.ProviderAnswerNotJson(_log, ProviderName);
            return ProviderSend.Nothing;
        }

        using (parsed)
        {
            if (parsed.RootElement.TryGetProperty("errors", out var errors)
                && errors.ValueKind == JsonValueKind.Array
                && errors.GetArrayLength() > 0)
            {
                WhisparrSyncLog.ProviderRefusedTheQuery(_log, ProviderName);
                return ProviderSend.Refused;
            }

            return parsed.RootElement.TryGetProperty("data", out var data)
                && data.ValueKind == JsonValueKind.Object
                    ? ProviderSend.Carrying(data.Clone())
                    : ProviderSend.Nothing;
        }
    }
}
