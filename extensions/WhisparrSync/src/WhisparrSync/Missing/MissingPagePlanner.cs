using System.Collections.Concurrent;
using Cove.Core.Auth;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

internal sealed class MissingPagePlanner(
    MissingSetReader sets,
    ProviderCatalogueSource catalogues,
    LibrarySceneIdentityPort library,
    InstanceCatalogueCache cache,
    ICurrentPrincipalAccessor principal,
    TimeProvider clock)
{
    // Each cover is one request, and ThePornDB takes few in a short time. More than this many would
    // keep the user waiting for the page. The bare cards past it show no cover.
    private const int MaxCoverReads = 16;

    internal async Task<MissingPageView> PlanAsync(
        MissingPageRequest request, MissingPageContext context, CancellationToken ct)
    {
        // Chosen once, so a page cannot mix two sources.
        var catalogue = catalogues(context.Source);

        if (request.Fresh)
        {
            cache.Forget();
        }

        var derived = await sets.ReadAsync(request, context, ct).ConfigureAwait(false);
        if (derived is not
            {
                Remaining: { } remaining,
                ProviderEntityId: { } providerEntityId,
                Provider: { } provider,
                Catalogue: { } held,
            })
        {
            return Refused(derived.Refusal, catalogue);
        }

        var asksForExcluded = InstanceCatalogueQuery.AsksForExcluded(request.Filters);
        if ((asksForExcluded ? derived.Excluded : remaining) is not { } listed)
        {
            return Refused(MissingRefusalKind.WhisparrExcludedScenesNotRead, catalogue);
        }

        var entity = new ProviderCatalogueRequest(request.Kind, providerEntityId);
        var counted = await sets.SourceSizeAsync(context, entity, held, ct).ConfigureAwait(false);

        var page = InstanceCatalogueQuery.PageOf(
            listed,
            request.Page,
            request.PerPage,
            request.Sort,
            request.TitleSearch,
            asksForExcluded ? WithoutStatus(request.Filters) : request.Filters);

        var excluded = derived.Excluded?.Count ?? 0;
        var menus = InstanceCatalogueQuery.FacetsOf(
            listed, remaining, excluded, held.Listed.Value ?? [], request.Filters);

        // Asked for the page's own scenes after the slice, so the read is bounded by one page. An
        // answer that names no stage states no download, and the page stands without it.
        var downloads = (await context.Instance
                .ReadDownloadsAsync([.. page.Scenes.Select(scene => scene.InstanceSceneId).OfType<int>()], ct)
                .ConfigureAwait(false))
            .Value;

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

        List<MissingCard> cards =
        [
            .. page.Scenes.Select(scene => CardFor(scene, asksForExcluded, today, catalogue) with
            {
                Downloads = scene.InstanceSceneId is { } sceneId
                    ? WhisparrText.For(principal.Current, downloads?.GetValueOrDefault(sceneId))
                    : [],
                WhisparrUrl = scene.InstanceSceneId is null
                    ? null
                    : WhisparrWebPage.Scene(context.PageAddress, scene.ProviderSceneId),
            }),
        ];
        await FillCoversAsync(cards, held.Covers, catalogue, ct).ConfigureAwait(false);

        return new MissingPageView(
            cards,
            page.CatalogueSize,
            page.MonitoredCount,
            derived.Listed.Count,
            counted,
            await sets.OnlyExcludedAreUnlistedAsync(context, entity, derived, counted, ct).ConfigureAwait(false),
            excluded,
            cards.Count == 0 || asksForExcluded
                ? null
                : await UnmatchedVideosAsync(request, context.Source, provider.IdentityEndpoint, ct)
                    .ConfigureAwait(false),
            derived.Refusal,
            menus,
            catalogue.ProviderName);
    }

    private static Dictionary<string, string> WithoutStatus(IReadOnlyDictionary<string, string> filters)
        => filters
            .Where(filter => filter.Key != InstanceCatalogueQuery.StatusFacet)
            .ToDictionary(StringComparer.Ordinal);

    private async Task<MissingUnmatchedVideos?> UnmatchedVideosAsync(
        MissingPageRequest request, MetadataSource source, string identityEndpoint, CancellationToken ct)
    {
        var videos = await library
            .CountWithoutSourceIdAsync(source, new MonitoredEntity(request.Kind, request.CoveId), ct)
            .ConfigureAwait(false);

        return videos.Count == 0
            ? null
            : new MissingUnmatchedVideos(
                videos.Count, videos.Total, EndpointMatchGuard.RegistrableDomain(identityEndpoint));
    }

    // A card Whisparr named no cover for takes the source's own picture. A source that holds no
    // cover pictures leaves the list as composed.
    private static async Task FillCoversAsync(
        List<MissingCard> cards,
        ConcurrentDictionary<string, string> held,
        IProviderCatalogue catalogue,
        CancellationToken ct)
    {
        if (catalogue is not IReadsSceneCover reading)
        {
            return;
        }

        var bare = Enumerable.Range(0, cards.Count)
            .Where(at => cards[at].CoverUrl is null)
            .Take(MaxCoverReads)
            .ToArray();
        if (bare.Length == 0)
        {
            return;
        }

        await Task.WhenAll(bare.Select(at => cards[at].ProviderSceneId)
                .Where(scene => !held.ContainsKey(scene))
                .Select(async scene =>
                {
                    if (await reading.ReadSceneCoverAsync(scene, ct).ConfigureAwait(false) is { } cover)
                    {
                        held[scene] = cover;
                    }
                }))
            .ConfigureAwait(false);

        foreach (var at in bare)
        {
            if (held.GetValueOrDefault(cards[at].ProviderSceneId) is { Length: > 0 } cover)
            {
                cards[at] = cards[at] with { CoverUrl = cover };
            }
        }
    }

    private static MissingCard CardFor(
        WhisparrCatalogueScene scene, bool excluded, DateOnly today, IProviderCatalogue catalogue)
        => new(
            scene.ProviderSceneId,
            scene.Title,
            scene.ReleaseDate,
            scene.CoverUrl,
            catalogue.SceneAddress(scene.ProviderSceneId),
            scene.StudioName,
            scene.Description,
            [.. scene.Performers.Select(
                performer => new MissingPerformerChip(performer.ForeignId, performer.Name))],
            (excluded, scene.Monitored) switch
            {
                (true, _) => WhisparrEntityState.Excluded,
                (_, true) => WhisparrEntityState.Monitored,
                _ => WhisparrEntityState.Unmonitored,
            },
            InstanceCatalogueQuery.DateOf(scene) > today,
            []);

    private static MissingPageView Refused(MissingRefusalKind refusal, IProviderCatalogue catalogue)
        => new(
            [],
            CatalogueSize: 0,
            MonitoredCount: 0,
            InstanceCatalogueCount: 0,
            ProviderCatalogueCount: null,
            OnlyExcludedAreUnlisted: false,
            ExcludedCount: 0,
            UnmatchedVideos: null,
            refusal,
            [],
            catalogue.ProviderName);
}
