using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Providers;

// REST, because the GraphQL address Cove is configured with answers a scene query with the page
// size as its count and a null scene list, and no error.
internal sealed class ThePornDbCatalogue : IProviderCatalogue, IReadsSceneCover
{
    internal const string ProviderName = "ThePornDB";

    // Where ThePornDB shows a scene. It serves its API at another address, and identity rows are
    // written under a third.
    internal const string SiteBase = "https://theporndb.net";

    // Never use it as the identity spelling, or every scene in the library reads as missing.
    // EndpointMatchGuard.SameSource does not catch that, because both addresses share one domain.
    internal const string ApiBase = "https://api.theporndb.net";

    // A search is ordered by relevance, so an exact match not found within these pages is not found
    // by reading on.
    internal const int MaxLookupPages = 5;

    // Each costs up to two requests, from the same small allowance as the pages and covers of the
    // Missing tab.
    private const int MostEntitiesPerCount = 5;

    internal const string NewestFirst = "recently_released";

    private const string ScenesRoute = "scenes";
    private const string SitesRoute = "sites";
    private const string PerformersRoute = "performers";

    private readonly ProviderExchange _exchange;
    private readonly ProviderEndpointPort _endpoints;
    private readonly ILogger _log;

    public ThePornDbCatalogue(
        HttpClient http,
        ProviderEndpointPort endpoints,
        ProviderPacer pacer,
        ILogger<ThePornDbCatalogue> log)
    {
        _exchange = new ProviderExchange(http, pacer, log, ProviderName);
        _endpoints = endpoints;
        _log = log;
    }

    string IProviderCatalogue.ProviderName => ProviderName;

    // The site's scene path takes the identifier Cove stores. Its /movies/ path is for feature movies.
    // A scene row's `url` is the studio's own address.
    public string? SceneAddress(string providerSceneId)
        => string.IsNullOrWhiteSpace(providerSceneId)
            ? null
            : $"{SiteBase}/scenes/{Uri.EscapeDataString(providerSceneId)}";

    // One row is asked for, because only the total beside the rows is read.
    public async Task<int?> ReadCatalogueSizeAsync(
        ProviderCatalogueRequest request, CancellationToken ct)
        => await ScopeEntryAsync(request, ct).ConfigureAwait(false) is { } scoped
            && await ScenesAsync(scoped, page: 1, pageSize: 1, ct).ConfigureAwait(false) is { } answered
            ? ProviderLookup.Number(Meta(answered), "total")
            : null;

    // One count for each entity, added up. So a scene with two of the performers is in the sum twice.
    public async Task<ProviderSceneCount?> CountScenesAsync(
        WhisparrEntityKind kind, IReadOnlyList<string> providerEntityIds, CancellationToken ct)
    {
        if (providerEntityIds.Count > MostEntitiesPerCount)
        {
            return null;
        }

        var sizes = await Task.WhenAll(providerEntityIds.Select(
                id => ReadCatalogueSizeAsync(new ProviderCatalogueRequest(kind, id), ct)))
            .ConfigureAwait(false);
        string[] counted = [.. providerEntityIds.Where((_, at) => sizes[at] is not null)];
        return counted.Length == 0 ? null : new ProviderSceneCount(sizes.Sum() ?? 0, counted);
    }

    // It refuses a larger page.
    public int ScenesPerPage => 25;

    public async Task<ReadScenePage?> OpenScenesAsync(
        ProviderCatalogueRequest request, CancellationToken ct)
        => await ScopeEntryAsync(request, ct).ConfigureAwait(false) is { } scoped
            ? (page, pageCt) => ReadScenePageAsync(scoped, page, pageCt)
            : null;

    private async Task<IReadOnlyList<string>?> ReadScenePageAsync(
        (string Key, string Value) scoped, int page, CancellationToken ct)
        => await ScenesAsync(scoped, page, ScenesPerPage, ct).ConfigureAwait(false) is { } answered
                ? ProviderLookup.Ids(answered, "data")
                : null;

    private async Task<JsonElement?> ScenesAsync(
        (string Key, string Value) scoped, int page, int pageSize, CancellationToken ct)
    {
        if (_endpoints.Resolve(MetadataSource.ThePornDb) is not { } resolved)
        {
            return null;
        }

        var query = Query(
            ("page", page.ToString(CultureInfo.InvariantCulture)),
            ("per_page", pageSize.ToString(CultureInfo.InvariantCulture)),
            ("orderBy", NewestFirst),
            scoped);
        return (await AskAsync(resolved, ScenesRoute, query, ct).ConfigureAwait(false)).Body;
    }

    // `background` is the widescreen picture, served by the provider. `image` has the same shape
    // but is on the studio's site, which refuses some requests. `poster` is tall, so a card crops
    // most of it, and it comes last.
    public async Task<string?> ReadSceneCoverAsync(string providerSceneId, CancellationToken ct)
    {
        if (_endpoints.Resolve(MetadataSource.ThePornDb) is not { } resolved)
        {
            return null;
        }

        var answered = await OneAsync(resolved, ScenesRoute, providerSceneId, ct).ConfigureAwait(false);
        if (answered.Outcome is ProviderOutcome.Refused)
        {
            return string.Empty;
        }

        return EntityIn(answered) is { } scene
            ? Sized(scene, "background") ?? ProviderLookup.Text(scene, "poster") ?? string.Empty
            : null;
    }

    // The sized variants of one picture, narrowest first past the card's own width. The address is
    // a plain string where the provider offers no variants.
    private static string? Sized(JsonElement row, string property)
    {
        if (!row.TryGetProperty(property, out var sizes))
        {
            return null;
        }

        if (sizes.ValueKind == JsonValueKind.String)
        {
            return sizes.GetString() is { Length: > 0 } only ? only : null;
        }

        if (sizes.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var size in (string[])["medium", "large", "full", "small"])
        {
            if (ProviderLookup.Text(sizes, size) is { Length: > 0 } address)
            {
                return address;
            }
        }

        return null;
    }

    // Each search route matches on a substring and orders by relevance, so the exact match is made
    // here.
    public async Task<ProviderIdentityLookup> LookUpByNameAsync(
        WhisparrEntityKind kind, string name, IReadOnlyList<string> aliases, CancellationToken ct)
    {
        if (_endpoints.Resolve(MetadataSource.ThePornDb) is not { } resolved)
        {
            return new ProviderIdentityLookup(ProviderLookupOutcome.NotReached);
        }

        return await ProviderLookup.FirstDecidedAsync(
            name,
            aliases,
            candidate => SearchExactAsync(resolved, kind, candidate, ct)).ConfigureAwait(false);
    }

    // It answers one scene at a time.
    public int ScenesPerFingerprintRead => 1;

    public async Task<IReadOnlyList<SceneFingerprint>?> ReadFingerprintsAsync(
        IReadOnlyList<string> providerSceneIds, CancellationToken ct)
    {
        if (_endpoints.Resolve(MetadataSource.ThePornDb) is not { } resolved)
        {
            return null;
        }

        var id = providerSceneIds.Single();
        var answered = await OneAsync(resolved, ScenesRoute, id, ct).ConfigureAwait(false);
        if (answered.Outcome is ProviderOutcome.Refused)
        {
            return [];
        }

        return answered.Body is { } body
            ? [.. ProviderLookup.Fingerprints(id, body.GetProperty("data"), "hashes", "type")]
            : null;
    }

    private static JsonElement Meta(JsonElement answer)
        => answer.TryGetProperty("meta", out var meta) && meta.ValueKind == JsonValueKind.Object
            ? meta
            : default;

    // The provider spells an identifier as a number on one route and as text on another.
    private static string? Identifier(JsonElement row, string property)
        => ProviderLookup.Number(row, property)?.ToString(CultureInfo.InvariantCulture)
            ?? ProviderLookup.Text(row, property);

    private static bool IsNumeric(string value)
        => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    private static string Query(params (string Key, string Value)[] pairs)
    {
        var composed = new StringBuilder();
        foreach (var (key, value) in pairs)
        {
            composed.Append(composed.Length == 0 ? '?' : '&');
            composed.Append(Uri.EscapeDataString(key));
            composed.Append('=');
            composed.Append(Uri.EscapeDataString(value));
        }

        return composed.ToString();
    }

    // Null where the entity has no identifier the scene route accepts.
    private async Task<(string Key, string Value)?> ScopeEntryAsync(
        ProviderCatalogueRequest request, CancellationToken ct)
    {
        if (_endpoints.Resolve(MetadataSource.ThePornDb) is not { } resolved)
        {
            return null;
        }

        var id = request.ProviderEntityId;
        var (collection, property, key) = request.Kind == WhisparrEntityKind.Performer
            ? (PerformersRoute, "_id", "performer_id")
            : (SitesRoute, "id", "site_id");

        var numeric = IsNumeric(id)
            ? id
            : await NumericIdAsync(resolved, collection, id, property, ct).ConfigureAwait(false);
        return numeric is null ? null : (key, numeric);
    }

    // The scene route refuses the identifier Cove stores, so one read converts it. Not cached,
    // because the configured source can change.
    private async Task<string?> NumericIdAsync(
        ResolvedProvider resolved,
        string collection,
        string storedId,
        string property,
        CancellationToken ct)
    {
        var answered = await OneAsync(resolved, collection, storedId, ct).ConfigureAwait(false);
        return EntityIn(answered) is { } entity ? Identifier(entity, property) : null;
    }

    // Refused where the provider does not have it.
    private Task<ProviderSend> OneAsync(
        ResolvedProvider resolved, string collection, string storedId, CancellationToken ct)
        => AskAsync(resolved, $"{collection}/{Uri.EscapeDataString(storedId)}", string.Empty, ct);

    private static JsonElement? EntityIn(ProviderSend answered)
        => answered.Body is { } body
            && body.TryGetProperty("data", out var entity)
            && entity.ValueKind == JsonValueKind.Object
                ? entity
                : null;

    private async Task<ProviderIdentityLookup> SearchExactAsync(
        ResolvedProvider resolved, WhisparrEntityKind kind, string term, CancellationToken ct)
    {
        var (collection, property) = kind == WhisparrEntityKind.Performer
            ? (PerformersRoute, "id")
            : (SitesRoute, "uuid");

        for (var page = 1; page <= MaxLookupPages; page++)
        {
            var answered = await AskAsync(
                    resolved,
                    collection,
                    Query(("q", term), ("page", page.ToString(CultureInfo.InvariantCulture))),
                    ct)
                .ConfigureAwait(false);

            if (answered.Body is not { } body)
            {
                return ProviderIdentityLookup.NotFoundOut(answered);
            }

            if (!body.TryGetProperty("data", out var rows)
                || rows.ValueKind != JsonValueKind.Array)
            {
                return new ProviderIdentityLookup(ProviderLookupOutcome.Unmatched);
            }

            if (ProviderLookup.ExactMatch(rows, term, row => Identifier(row, property)) is { } decided)
            {
                return decided;
            }

            if (page >= (ProviderLookup.Number(Meta(body), "last_page") ?? 1))
            {
                break;
            }
        }

        return new ProviderIdentityLookup(ProviderLookupOutcome.Unmatched);
    }

    // No body where no catalogue arrived: no whole answer, a status that is not a success, or a
    // body carrying the provider's own refusal.
    private Task<ProviderSend> AskAsync(
        ResolvedProvider resolved, string collection, string query, CancellationToken ct)
        => _exchange.AskAsync(
            resolved.MaxRequestsPerMinute, () => Compose(resolved, collection, query), Read, ct);

    // The API address, because this provider serves no catalogue at the configured one.
    private static HttpRequestMessage Compose(
        ResolvedProvider resolved, string collection, string query)
    {
        var message = new HttpRequestMessage(
            HttpMethod.Get, $"{ApiBase}/{collection}{query}");
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", resolved.ApiKey);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return message;
    }

    private ProviderSend Read(JsonElement root)
    {
        if (root.TryGetProperty("errors", out _) || root.TryGetProperty("message", out _))
        {
            WhisparrSyncLog.ProviderRefusedTheQuery(_log, ProviderName);
            return ProviderSend.Refused;
        }

        return root.TryGetProperty("data", out _)
            ? ProviderSend.Carrying(root.Clone())
            : ProviderSend.Nothing;
    }
}
