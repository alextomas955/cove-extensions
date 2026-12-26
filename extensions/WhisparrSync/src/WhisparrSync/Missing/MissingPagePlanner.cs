using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Monitoring;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

// Page is counted from one. Sort, TitleSearch and the filter keys and values are opaque strings the
// provider itself issued. MenusAlreadyHeld skips the facet menu read, which costs one provider call
// per menu and answers the same between pages. Fresh reads the instance's catalogue again rather
// than the copy held from an earlier page.
internal sealed record MissingPageRequest(
    WhisparrEntityKind Kind,
    int CoveId,
    int Page,
    int PerPage,
    string? Sort,
    string? TitleSearch,
    IReadOnlyDictionary<string, string> Filters,
    bool MenusAlreadyHeld,
    bool Fresh = false);

// Source is the metadata source the instance identifies scenes by, read once for the operation.
// PageAddress is where the Open in Whisparr links are built.
internal sealed record MissingPageContext(
    MetadataSource Source,
    ResolvedProvider? Provider,
    WhisparrInstance Instance,
    Uri PageAddress)
{
    // Null beside the refusal where no connection is configured, or where the instance did not say
    // which metadata source it reads: without the source no identifier can be resolved.
    internal static (MissingPageContext? Context, MissingRefusalKind Refusal) Of(
        WhisparrTarget? target, ProviderEndpointPort endpoints)
        => target switch
        {
            null => (null, MissingRefusalKind.NoInstanceConnected),
            { Source: { } source } => (
                new MissingPageContext(
                    source, endpoints.Resolve(source), target.Instance, target.PageAddress),
                MissingRefusalKind.None),
            _ => (null, MissingRefusalKind.WhisparrCatalogueNotRead),
        };
}

// The owned scenes and the exclusions are subtracted over the instance's whole catalogue before it
// is paged, so a page inside the range is full and nothing is fetched to fill one.
internal sealed class MissingPagePlanner(
    MissingIdentityResolver identities,
    ProviderCatalogueSource catalogues,
    OwnedScenePort owned,
    LibrarySceneIdentityPort library,
    InstanceCatalogueCache cache)
{
    // The source holds every caller to a number of requests a minute and each cover is one request,
    // so a page past this many bare cards leaves the rest of them without a cover.
    private const int MaxCoverReads = 40;

    // One query's worth of identifiers. The whole catalogue is asked about, so it travels in
    // batches rather than as one parameter list whose length is the entity's catalogue.
    private const int OwnedQueryBatch = 500;

    internal string ProviderName(MetadataSource source) => catalogues(source).ProviderName;

    internal async Task<MissingPageView> PlanAsync(
        MissingPageRequest request, MissingPageContext context, CancellationToken ct)
    {
        // Chosen once for the whole plan. A page composed against two catalogues would carry one
        // source's scenes under the other's orderings.
        var catalogue = catalogues(context.Source);

        if (request.Fresh)
        {
            cache.Forget();
        }

        var derived = await RemainingForAsync(request, context, ct).ConfigureAwait(false);
        if (derived is not
            {
                Remaining: { } remaining,
                ProviderEntityId: { } providerEntityId,
                Provider: { } provider,
            })
        {
            return Refused(derived.Refusal, catalogue);
        }

        var counted = await catalogue
            .ReadCatalogueSizeAsync(new ProviderCatalogueRequest(request.Kind, providerEntityId), ct)
            .ConfigureAwait(false);

        var page = InstanceCatalogueLogic.PageOf(
            remaining,
            request.Page,
            request.PerPage,
            request.Sort,
            request.TitleSearch,
            request.Filters);

        var menus = request.MenusAlreadyHeld
            ? []
            : InstanceCatalogueLogic.FacetsOf(remaining);

        // Asked for the page's own scenes after the slice, so the read is bounded by one page whatever
        // the catalogue holds. The catalogue itself may be held from an earlier page, and the queue
        // is read fresh on every page.
        // An answer that names no stage states no download, and the page stands without it.
        var downloads = (await context.Instance
                .ReadDownloadsAsync([.. page.Scenes.Select(scene => scene.InstanceSceneId).OfType<int>()], ct)
                .ConfigureAwait(false))
            .Value;

        List<MissingCard> cards =
        [
            .. page.Scenes.Select(scene => CardFor(scene, catalogue) with
            {
                Download = scene.InstanceSceneId is { } sceneId ? downloads?.GetValueOrDefault(sceneId) : null,
                WhisparrUrl = scene.InstanceSceneId is null
                    ? null
                    : WhisparrWebPage.Scene(context.PageAddress, scene.ProviderSceneId),
            }),
        ];
        await FillCoversAsync(cards, catalogue, ct).ConfigureAwait(false);

        return new MissingPageView(
            cards,
            page.CatalogueSize,
            derived.Listed,
            counted,
            derived.Excluded,
            cards.Count == 0
                ? null
                : await UnmatchedVideosAsync(request, context.Source, provider.IdentityEndpoint, ct)
                    .ConfigureAwait(false),
            derived.Refusal,
            menus,
            catalogue.ProviderName);
    }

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

    // A card the instance named no cover for takes the source's own picture. The shared pacer holds
    // the minute's total. A source holding no cover role leaves the list as composed.
    private static async Task FillCoversAsync(
        List<MissingCard> cards, IProviderCatalogue catalogue, CancellationToken ct)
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

        var covers = await Task.WhenAll(
                bare.Select(at => reading.ReadSceneCoverAsync(cards[at].ProviderSceneId, ct)))
            .ConfigureAwait(false);

        for (var at = 0; at < bare.Length; at++)
        {
            if (covers[at] is { Length: > 0 } cover)
            {
                cards[bare[at]] = cards[bare[at]] with { CoverUrl = cover };
            }
        }
    }


    private static MissingRefusalKind RefusalFor(WhisparrAnswer catalogue)
        => catalogue switch
        {
            { NotFound: true } => MissingRefusalKind.EntityNotInWhisparr,
            { Outcome: WhisparrOutcome.TooLarge } => MissingRefusalKind.WhisparrCatalogueTooLarge,
            _ => MissingRefusalKind.WhisparrCatalogueNotRead,
        };

    // Asked in batches, and each batch's answer is applied before the next is asked, so nothing
    // crossing a batch boundary is retained. What the derivation holds at once is one batch's
    // identifiers plus the scenes that remain.
    //
    // The entity's whole catalogue is still held while a page is composed: the instance's read of
    // it carries no paging, and the sort, the facet menus and the page slice are all derived from
    // the whole set.
    private async Task<List<WhisparrCatalogueScene>> MissingAmongAsync(
        string identityEndpoint,
        IReadOnlyList<WhisparrCatalogueScene> scenes,
        CancellationToken ct)
    {
        var missing = new List<WhisparrCatalogueScene>(scenes.Count);
        for (var at = 0; at < scenes.Count; at += OwnedQueryBatch)
        {
            var batch = scenes.Skip(at).Take(OwnedQueryBatch).ToArray();
            var held = await owned
                .ReadOwnedAsync(
                    identityEndpoint, [.. batch.Select(scene => scene.ProviderSceneId)], ct)
                .ConfigureAwait(false);

            missing.AddRange(batch.Where(scene => !held.Contains(scene.ProviderSceneId)));
        }

        return missing;
    }

    // The number of scenes missing, not the catalogue's size. Null and zero are different answers:
    // zero is nothing missing, and null claims nothing at all.
    internal async Task<MissingCountView> CountAsync(
        MissingPageRequest request, MissingPageContext context, CancellationToken ct)
    {
        // Derived the way the page under the tab derives it, so the figure cannot count a scene the
        // page does not show. A figure the reader cannot reconcile with the list is worse than none.
        var derived = await RemainingForAsync(request, context, ct)
            .ConfigureAwait(false);

        // A number beside the tab reads as the whole answer, which a list the tab itself states is
        // incomplete cannot support.
        return derived is { Remaining: not null, ProviderEntityId: { } providerEntityId }
            && await ListIsIncompleteAsync(
                    context,
                    new ProviderCatalogueRequest(request.Kind, providerEntityId),
                    derived.Listed,
                    ct)
                .ConfigureAwait(false)
                ? new MissingCountView(null)
                : new MissingCountView(derived.Remaining?.Count);
    }

    // The instance is not reading the entity's scenes in, and the source counts more than it lists or
    // answered no count. The source is asked last, because its requests are paced and most entities
    // are settled by the instance's own answer.
    private async Task<bool> ListIsIncompleteAsync(
        MissingPageContext context, ProviderCatalogueRequest entity, int listed, CancellationToken ct)
    {
        var held = await context.Instance
            .ReadEntityAsync(entity.Kind, entity.ProviderEntityId, ct)
            .ConfigureAwait(false);
        if (held.Value?.ReadsCatalogue != false)
        {
            return false;
        }

        var counted = await catalogues(context.Source)
            .ReadCatalogueSizeAsync(entity, ct)
            .ConfigureAwait(false);
        return counted is null || counted > listed;
    }

    // Every scene the grid draws for the request's narrowing, in the grid's order, derived once
    // rather than page by page. Null where the set could not be derived whole, which includes an
    // exclusion list that did not arrive: the set would then carry the scenes the reader excluded.
    internal async Task<IReadOnlyList<string>?> NarrowedSceneIdsAsync(
        MissingPageRequest request, MissingPageContext context, CancellationToken ct)
    {
        if (await RemainingForAsync(request, context, ct).ConfigureAwait(false)
            is not { Refusal: MissingRefusalKind.None, Remaining: { } remaining })
        {
            return null;
        }

        return [.. InstanceCatalogueLogic
            .NarrowedInOrder(remaining, request.Sort, request.TitleSearch, request.Filters)
            .Select(scene => scene.ProviderSceneId)];
    }

    // The entity's missing set before any narrowing or paging. Remaining is null under a refusal that
    // left no set at all, which is distinct from an empty one: an empty set is the instance listing a
    // catalogue this reader is missing none of. A set answered beside a refusal is one the refusal
    // says something about rather than one it withheld.
    //
    // Listed is how many scenes the instance lists, and Excluded how many its exclusion list took out
    // of the ones the library does not hold. Provider and ProviderEntityId are what the set was read
    // with, and are set wherever Remaining is.
    private sealed record MissingSet(
        List<WhisparrCatalogueScene>? Remaining,
        MissingRefusalKind Refusal,
        int Listed = 0,
        int Excluded = 0,
        ResolvedProvider? Provider = null,
        string? ProviderEntityId = null);

    // The page, the count and the monitor-all set pass the same gates before the set is derived, so
    // a gate cannot apply to one of them and not the others.
    private async Task<MissingSet> RemainingForAsync(
        MissingPageRequest request, MissingPageContext context, CancellationToken ct)
    {
        if (context.Provider is not { } provider)
        {
            return new MissingSet(null, MissingRefusalKind.NoMetadataProviderConfigured);
        }

        var identity = await identities
            .ResolveAsync(request.Kind, request.CoveId, context.Source, ct)
            .ConfigureAwait(false);

        // A lookup that did not reach the source states nothing about which entity it holds, so it
        // refuses as unreachable rather than as no identifier.
        if (identity.ProviderEntityId is not { Length: > 0 } providerEntityId)
        {
            return new MissingSet(
                null,
                identity.WasReached
                    ? MissingRefusalKind.NoProviderIdForEntity
                    : MissingRefusalKind.ProviderUnreachable);
        }

        var remaining = await RemainingAsync(
            request.Kind, providerEntityId, provider, context, ct).ConfigureAwait(false);

        return remaining with { Provider = provider, ProviderEntityId = providerEntityId };
    }

    // What the instance lists, less what the library already holds, less what the reader excluded on
    // the instance. Both subtractions are applied over the whole catalogue rather than one page.
    private async Task<MissingSet> RemainingAsync(
        WhisparrEntityKind kind,
        string providerEntityId,
        ResolvedProvider provider,
        MissingPageContext context,
        CancellationToken ct)
    {
        var listed = await cache.ReadAsync(
                context.Instance.Binding, context.Instance, context.Source, kind, providerEntityId, ct)
            .ConfigureAwait(false);
        if (listed.Value is not { } scenes)
        {
            return new MissingSet(null, RefusalFor(listed));
        }

        var missing = await MissingAmongAsync(provider.IdentityEndpoint, scenes, ct)
            .ConfigureAwait(false);

        // The instance narrows its exclusion list by one identifier at most, so a page reads the
        // whole list, reduced to this set's own identifiers as it arrives. Nothing missing is nothing
        // to subtract, and asks nothing.
        var excluded = await context.Instance
            .ReduceExclusionsAsync([.. missing.Select(scene => scene.ProviderSceneId)], ct)
            .ConfigureAwait(false);

        // An exclusion list that did not arrive whole answers the set without the subtraction, under
        // the refusal naming what could not be read. The scenes this reader excluded are back in it,
        // so the surface says so rather than presenting the list as the missing set.
        if (excluded.Value is not { } named)
        {
            return new MissingSet(
                missing, MissingRefusalKind.WhisparrExclusionsNotRead, scenes.Count);
        }

        List<WhisparrCatalogueScene> kept = named.Count == 0
            ? missing
            : [.. missing.Where(scene => !named.Contains(scene.ProviderSceneId))];
        return new MissingSet(
            kept, MissingRefusalKind.None, scenes.Count, missing.Count - kept.Count);
    }

    // Every card came off an entry the instance holds, so its state is the row's own monitored flag
    // and never a status asked for afterwards.
    private static MissingCard CardFor(WhisparrCatalogueScene scene, IProviderCatalogue catalogue)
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
            scene.Monitored ? MissingSceneState.Monitored : MissingSceneState.Unmonitored);

    private static MissingPageView Refused(MissingRefusalKind refusal, IProviderCatalogue catalogue)
        => new(
            [],
            0,
            InstanceCatalogueCount: 0,
            ProviderCatalogueCount: null,
            ExcludedCount: 0,
            UnmatchedVideos: null,
            refusal,
            [],
            catalogue.ProviderName);
}
