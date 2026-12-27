using System.Net.Mime;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Identity;

namespace WhisparrSync.Providers;

// Every request is one POST to the configured endpoint, and no member takes a path, verb or query
// string from a caller. StashDB answers an authentication failure with 200 and an `errors` member,
// so a status alone does not say whether a body carries a catalogue.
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

    // Not the bearer scheme. A bearer header is accepted, answered with 200 and refused inside the
    // body, so a client sending one reads as reaching a catalogue that is always empty.
    internal const string ApiKeyHeader = "ApiKey";

    // The message of the error it refuses a key with inside a success.
    private const string NotAuthorized = "not authorized";

    // Where StashDB shows a scene to a reader, which is not where it serves its API.
    internal const string SiteBase = "https://stashdb.org";

    internal const string ProviderName = "StashDB";

    // The scene query's scope keys are the provider's own field spellings.
    private const string PerformerScopeKey = "performers";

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
        var answered = await AskAsync(CountQuery, Scope(request), ct).ConfigureAwait(false);
        return answered.Body is { } data && data.TryGetProperty("queryScenes", out var result)
            ? ProviderLookup.Number(result, "count")
            : null;
    }

    // A studio is found exactly by the provider itself. A performer has no exact find-by-name, so
    // its search result is filtered here and several exact matches answer as ambiguity rather than
    // as whichever the provider returned first.
    public async Task<ProviderIdentityLookup> LookUpByNameAsync(
        WhisparrEntityKind kind, string name, IReadOnlyList<string> aliases, CancellationToken ct)
        => await ProviderLookup.FirstDecidedAsync(
            name,
            aliases,
            candidate => kind == WhisparrEntityKind.Performer
                ? PerformerByNameAsync(candidate, ct)
                : StudioByNameAsync(candidate, ct)).ConfigureAwait(false);

    // A studio counts its own scenes, not its descendants'. One row is asked for because the answer
    // is the count beside the rows and never the rows themselves.
    private static JsonObject Scope(ProviderCatalogueRequest request)
        => new()
        {
            ["input"] = new JsonObject
            {
                ["page"] = 1,
                ["per_page"] = 1,
                ["sort"] = SortByDate,
                ["direction"] = DescendingFirst,
                [ScopeKeyFor(request.Kind)] = Criterion(request.ProviderEntityId),
            },
        };

    private static JsonObject Criterion(string value)
        => new() { ["value"] = new JsonArray(value), ["modifier"] = "INCLUDES" };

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
            > 1 => new ProviderIdentityLookup(ProviderLookupOutcome.Ambiguous),
            _ => new ProviderIdentityLookup(ProviderLookupOutcome.Unmatched),
        };
    }

    // No body where no catalogue arrived: no whole answer, a status that is not a success, or a body
    // carrying the provider's own errors.
    private Task<ProviderSend> AskAsync(string query, JsonObject variables, CancellationToken ct)
    {
        if (_endpoints.Resolve(MetadataSource.StashDb) is not { } resolved)
        {
            return Task.FromResult(ProviderSend.Nothing);
        }

        var body = new JsonObject { ["query"] = query, ["variables"] = variables }.ToJsonString();

        return _exchange.AskAsync(
            resolved.MaxRequestsPerMinute, () => Compose(resolved, body), Parse, ct);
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
            var root = parsed.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ProviderSend.Nothing;
            }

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
}
