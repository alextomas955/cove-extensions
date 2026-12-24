using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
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
    WhisparrBinding Binding,
    MetadataSource Source,
    ResolvedProvider? Provider,
    IWhisparrClient Instance,
    Uri PageAddress);

// The owned scenes and the exclusions are subtracted over the instance's whole catalogue before it
// is paged, so a page inside the range is full and nothing is fetched to fill one.
internal sealed class MissingPagePlanner(
    MissingIdentityResolver identities,
    ProviderCatalogueSource catalogues,
    IOwnedScenePort owned,
    InstanceCatalogueCache cache)
{
    // One query's worth of identifiers. The whole catalogue is asked about, so it travels in
    // batches rather than as one parameter list whose length is the entity's catalogue.
    private const int OwnedQueryBatch = 500;

    internal string ProviderName(MetadataSource source) => catalogues(source).ProviderName;

    internal async Task<MissingPageView> PlanAsync(
        MissingPageRequest request, MissingPageContext context, ILogger log, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);

        // Chosen once for the whole plan. A page composed against two catalogues would carry one
        // source's scenes under the other's orderings.
        var catalogue = catalogues(context.Source);

        if (request.Fresh)
        {
            cache.Forget();
        }

        var derived = await RemainingForAsync(request, context, log, ct).ConfigureAwait(false);
        if (derived is not
            {
                Remaining: { } remaining,
                ProviderEntityId: { } providerEntityId,
                Provider: { } provider,
            })
        {
            return Refused(request, derived.Refusal, catalogue);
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
        var downloads = await SceneDownloadReading.ReadAsync(
                context.Instance,
                context.Binding,
                [.. page.Scenes.Where(scene => scene.InstanceSceneId > 0)
                    .Select(scene => scene.InstanceSceneId)],
                log,
                ct)
            .ConfigureAwait(false);

        List<MissingCard> cards =
        [
            .. page.Scenes.Select(scene => CardFor(scene, catalogue) with
            {
                Download = downloads.GetValueOrDefault(scene.InstanceSceneId),
                WhisparrUrl = scene.InstanceSceneId > 0
                    ? WhisparrWebPage.Scene(context.PageAddress, scene.ProviderSceneId)
                    : null,
            }),
        ];
        await FillCoversAsync(cards, catalogue, ct).ConfigureAwait(false);

        return new MissingPageView(
            cards,
            page.CatalogueSize,
            // The instance listed its whole catalogue for the entity, so the figure is a count and
            // never a floor the source would not serve past.
            false,
            derived.Listed,
            counted,
            derived.Excluded,
            cards.Count == 0
                ? null
                : await UnmatchedVideosAsync(request, provider.IdentityEndpoint, ct)
                    .ConfigureAwait(false),
            request.Page,
            request.PerPage,
            page.LastPage,
            page.RangeFrom,
            page.RangeTo,
            derived.Refusal,
            menus,
            InstanceCatalogueLogic.Sorts,
            request.Sort is { Length: > 0 } sort ? sort : InstanceCatalogueLogic.NewestFirst,
            catalogue.ProviderName);
    }

    private async Task<MissingUnmatchedVideos?> UnmatchedVideosAsync(
        MissingPageRequest request, string identityEndpoint, CancellationToken ct)
    {
        var videos = await owned
            .CountWithoutSourceIdAsync(request.Kind, request.CoveId, identityEndpoint, ct)
            .ConfigureAwait(false);

        return videos.Count == 0
            ? null
            : new MissingUnmatchedVideos(
                videos.Count, videos.Total, EndpointMatchGuard.RegistrableDomain(identityEndpoint));
    }

    // A card the instance named no cover for takes the source's own picture. The reads are issued
    // for the composed page alone, so a page costs at most one read per card whatever the size of
    // the catalogue behind it, and the shared pacer still holds the minute's total. A source
    // holding no cover role leaves the list as composed.
    private static async Task FillCoversAsync(
        List<MissingCard> cards, IProviderCatalogue catalogue, CancellationToken ct)
    {
        if (catalogue is not IReadsSceneCover reading)
        {
            return;
        }

        var bare = Enumerable.Range(0, cards.Count)
            .Where(at => cards[at].CoverUrl is null)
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


    private static MissingRefusalKind RefusalFor(WhisparrCatalogueRefusal refusal)
        => refusal switch
        {
            WhisparrCatalogueRefusal.EntityNotHeld => MissingRefusalKind.EntityNotInWhisparr,
            WhisparrCatalogueRefusal.TooLargeToRead => MissingRefusalKind.WhisparrCatalogueTooLarge,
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
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);

        // Derived the way the page under the tab derives it, so the figure cannot count a scene the
        // page does not show. A figure the reader cannot reconcile with the list is worse than none.
        var derived = await RemainingForAsync(request, context, NullLogger.Instance, ct)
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
        var held = entity.Kind == WhisparrEntityKind.Studio
            ? await context.Instance.ReadStudioAsync(entity.ProviderEntityId, ct).ConfigureAwait(false)
            : await context.Instance.ReadPerformerAsync(entity.ProviderEntityId, ct)
                .ConfigureAwait(false);
        if (MonitoringProjector.ReadsCatalogueIn(held.Body) != false)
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
        MissingPageRequest request, MissingPageContext context, ILogger log, CancellationToken ct)
    {
        if (await RemainingForAsync(request, context, log, ct).ConfigureAwait(false)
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
        MissingPageRequest request, MissingPageContext context, ILogger log, CancellationToken ct)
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
            request.Kind, providerEntityId, provider, context, log, ct).ConfigureAwait(false);

        return remaining with { Provider = provider, ProviderEntityId = providerEntityId };
    }

    // What the instance lists, less what the library already holds, less what the reader excluded on
    // the instance. Both subtractions are applied over the whole catalogue rather than one page.
    private async Task<MissingSet> RemainingAsync(
        WhisparrEntityKind kind,
        string providerEntityId,
        ResolvedProvider provider,
        MissingPageContext context,
        ILogger log,
        CancellationToken ct)
    {
        var listed = await cache.ReadAsync(
                context.Binding, context.Instance, context.Source, kind, providerEntityId, log, ct)
            .ConfigureAwait(false);
        if (listed.Scenes is not { } scenes)
        {
            return new MissingSet(null, RefusalFor(listed.Refusal));
        }

        var missing = await MissingAmongAsync(provider.IdentityEndpoint, scenes, ct)
            .ConfigureAwait(false);
        var excluded = await ReadExcludedAsync(context, missing, ct).ConfigureAwait(false);

        // An exclusion list that did not arrive whole answers the set without the subtraction, under
        // the refusal naming what could not be read. The scenes this reader excluded are back in it,
        // so the surface says so rather than presenting the list as the missing set.
        if (!excluded.ReadCompleted)
        {
            return new MissingSet(
                missing, MissingRefusalKind.WhisparrExclusionsNotRead, scenes.Count);
        }

        List<WhisparrCatalogueScene> kept = excluded.Excluded.Count == 0
            ? missing
            : [.. missing.Where(scene => !excluded.Excluded.Contains(scene.ProviderSceneId))];
        return new MissingSet(
            kept, MissingRefusalKind.None, scenes.Count, missing.Count - kept.Count);
    }

    // Nothing kept is nothing to subtract, so no request is issued and the answer is a complete
    // reading of none rather than one that did not arrive.
    private static async Task<SceneExclusionReading> ReadExcludedAsync(
        MissingPageContext context, List<WhisparrCatalogueScene> kept, CancellationToken ct)
    {
        if (kept.Count == 0)
        {
            return SceneExclusionReading.Naming(new HashSet<string>(StringComparer.Ordinal));
        }

        // The instance narrows its exclusion list by one identifier at most, so a page reads the
        // whole list.
        // It is consumed as it arrives and each row is reduced to whether it names one of this
        // page's own identifiers, so nothing kept here grows with what the instance holds.
        return await context.Instance
            .ReduceExclusionsAsync([.. kept.Select(scene => scene.ProviderSceneId)], ct)
            .ConfigureAwait(false);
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
                performer => new MissingPerformerChip(
                    performer.ForeignId, performer.Name, performer.ImageUrl))],
            scene.Tags,
            scene.Monitored ? MissingSceneState.Monitored : MissingSceneState.Unmonitored);

    // The range is empty and no ordering is in force, because no provider was asked.
    private static MissingPageView Refused(
        MissingPageRequest request, MissingRefusalKind refusal, IProviderCatalogue catalogue)
        => new(
            [],
            0,
            SizeIsLowerBound: false,
            InstanceCatalogueCount: 0,
            ProviderCatalogueCount: null,
            ExcludedCount: 0,
            UnmatchedVideos: null,
            request.Page,
            request.PerPage,
            LastPage: 1,
            RangeFrom: 0,
            RangeTo: 0,
            refusal,
            [],
            [],
            SortInForce: null,
            catalogue.ProviderName);
}
