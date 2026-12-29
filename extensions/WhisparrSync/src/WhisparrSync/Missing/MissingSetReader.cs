using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

// The entity's missing set before any narrowing or paging. Remaining is null where a refusal left
// no set, which is not the same as an empty one. A set answered beside a refusal is one the refusal
// says something about.
//
// Listed leaves out the scenes the source deleted and Whisparr still lists, so that it compares with
// what the source counts. It is empty where no list was read. Excluded holds the ones its exclusion
// list took out of the ones the library does not hold, and is null where that list was not read.
// ExclusionListLength is null where the list was not asked for either, because the library holds every
// scene.
internal sealed record MissingSet(
    List<WhisparrCatalogueScene>? Remaining,
    MissingRefusalKind Refusal,
    IReadOnlyList<WhisparrCatalogueScene>? Excluded = null,
    int? ExclusionListLength = null,
    ResolvedProvider? Provider = null,
    string? ProviderEntityId = null,
    HeldCatalogue? Catalogue = null)
{
    internal IReadOnlyList<WhisparrCatalogueScene> Listed { get; init; } = [];
}

// The owned and the excluded scenes are subtracted over the whole catalogue before it is paged, so
// every page but the last is full.
internal sealed class MissingSetReader(
    MissingIdentityResolver identities,
    ProviderCatalogueSource catalogues,
    OwnedScenePort owned,
    InstanceCatalogueCache cache)
{
    // The whole catalogue is asked about, so its identifiers travel in batches and not as one
    // parameter list.
    private const int OwnedQueryBatch = 500;

    // The page, the count and the monitor-all set all come through here, so a gate applies to all
    // of them.
    internal async Task<MissingSet> ReadAsync(
        MissingPageRequest request, MissingPageContext context, CancellationToken ct)
    {
        if (context.Provider is not { } provider)
        {
            return new MissingSet(null, MissingRefusalKind.NoMetadataProviderConfigured);
        }

        var identity = await identities
            .ResolveAsync(request.Kind, request.CoveId, context.Source, ct)
            .ConfigureAwait(false);

        if (identity.ProviderEntityId is not { } providerEntityId)
        {
            return new MissingSet(null, identity.Refusal);
        }

        var catalogue = await cache.ReadAsync(
                context.Instance.Binding, context.Instance, context.Source, request.Kind, providerEntityId, ct)
            .ConfigureAwait(false);
        var remaining = await RemainingAsync(catalogue.Listed, provider, context, ct).ConfigureAwait(false);

        return remaining with
        {
            Listed = [.. catalogue.Listed.Value?.Where(scene => !scene.SourceDeletedIt) ?? []],
            Provider = provider,
            ProviderEntityId = providerEntityId,
            Catalogue = catalogue,
        };
    }

    private async Task<MissingSet> RemainingAsync(
        WhisparrAnswer<IReadOnlyList<WhisparrCatalogueScene>> listed,
        ResolvedProvider provider,
        MissingPageContext context,
        CancellationToken ct)
    {
        if (listed.Value is not { } scenes)
        {
            return new MissingSet(null, RefusalFor(listed));
        }

        var missing = await MissingAmongAsync(provider.IdentityEndpoint, scenes, ct)
            .ConfigureAwait(false);

        if (missing.Count == 0)
        {
            return new MissingSet(missing, MissingRefusalKind.None, []);
        }

        // Whisparr narrows its exclusion list by one identifier at most, so the whole list is read
        // and reduced to this set's identifiers as it arrives.
        var excluded = await context.Instance
            .ReadExclusionsAsync([.. missing.Select(scene => scene.ProviderSceneId)], ct)
            .ConfigureAwait(false);

        // The set is answered without the subtraction, under the refusal that says so. The scenes
        // the user excluded are back in it, and the page states that.
        if (excluded.Value is not { } list)
        {
            return new MissingSet(missing, MissingRefusalKind.WhisparrExclusionsNotRead);
        }

        var byExclusion = missing.ToLookup(scene => list.Named.Contains(scene.ProviderSceneId));
        return new MissingSet(
            [.. byExclusion[false]], MissingRefusalKind.None, [.. byExclusion[true]], list.Length);
    }

    // Each batch's answer is applied before the next is asked. The whole catalogue is still held
    // while a page is composed, because Whisparr's read of it has no paging.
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

    // The number of scenes missing, not the catalogue's size. Zero is nothing missing, and null
    // claims nothing.
    internal async Task<MissingCountView> CountAsync(
        MissingPageRequest request, MissingPageContext context, CancellationToken ct)
    {
        // Derived as the page derives it, so the figure cannot count a scene the page does not
        // show.
        var derived = await ReadAsync(request, context, ct)
            .ConfigureAwait(false);

        // A number beside the tab reads as the whole answer, so an incomplete list shows none.
        return derived is
        {
            Remaining: not null,
            ProviderEntityId: { } providerEntityId,
            Catalogue: { } catalogue,
        }
            && await ListIsIncompleteAsync(
                    context,
                    new ProviderCatalogueRequest(request.Kind, providerEntityId),
                    derived,
                    catalogue,
                    ct)
                .ConfigureAwait(false)
                ? new MissingCountView(null)
                : new MissingCountView(derived.Remaining?.Count);
    }

    // Whisparr never adds a scene on its exclusion list, so its own count can stay below the count
    // of the source for ever. An exclusion names no studio or performer, so only the source says
    // which scenes the entity has. False also where that was not read.
    //
    // The number of exclusions is compared first. Mostly there are too few of them, and then the
    // source is not asked: ThePornDB takes few requests in a short time.
    internal async Task<bool> OnlyExcludedAreUnlistedAsync(
        MissingPageContext context,
        ProviderCatalogueRequest entity,
        MissingSet derived,
        int? counted,
        CancellationToken ct)
    {
        if (derived is not { Excluded: { } excluded, Catalogue: { } catalogue }
            || counted is not { } size
            || size > ProviderScenePages.MostScenes(catalogues(context.Source))
            || size - derived.Listed.Count is not (> 0 and var unlisted))
        {
            return false;
        }

        var exclusions = derived.ExclusionListLength
            ?? (await context.Instance.ReadExclusionsAsync([], ct).ConfigureAwait(false)).Value?.Length;
        if (exclusions is not { } length || length - excluded.Count < unlisted)
        {
            return false;
        }

        catalogue.SourceScenes ??= await ProviderScenePages
            .ReadAsync(catalogues(context.Source), entity, size, ct)
            .ConfigureAwait(false);
        if (catalogue.SourceScenes is not { } scenes)
        {
            return false;
        }

        // Fewer than the count says: a page of the source came back short.
        List<string> left = [.. scenes.Except(derived.Listed.Select(scene => scene.ProviderSceneId))];
        if (left.Count < unlisted)
        {
            return false;
        }

        var leftOut = await context.Instance.ReduceExclusionsAsync(left, ct).ConfigureAwait(false);
        return leftOut.Value?.Count == left.Count;
    }

    // Held, because the tab reads its page again and again while a scene downloads.
    internal async Task<int?> SourceSizeAsync(
        MissingPageContext context, ProviderCatalogueRequest entity, HeldCatalogue catalogue, CancellationToken ct)
        => catalogue.SourceSize ??= await catalogues(context.Source)
            .ReadCatalogueSizeAsync(entity, ct)
            .ConfigureAwait(false);

    // True where Whisparr is not reading the entity's scenes in and the source counts more than it
    // lists, or answered no count. The source is asked last, because its requests are paced.
    private async Task<bool> ListIsIncompleteAsync(
        MissingPageContext context,
        ProviderCatalogueRequest entity,
        MissingSet derived,
        HeldCatalogue catalogue,
        CancellationToken ct)
    {
        var held = await context.Instance
            .ReadEntityAsync(entity.Kind, entity.ProviderEntityId, ct)
            .ConfigureAwait(false);
        if (held.Value?.ReadsCatalogue != false)
        {
            return false;
        }

        var counted = await SourceSizeAsync(context, entity, catalogue, ct).ConfigureAwait(false);
        return counted is not { } size
            || (size > derived.Listed.Count
                && !await OnlyExcludedAreUnlistedAsync(context, entity, derived, size, ct).ConfigureAwait(false));
    }

    // Every scene the grid draws for the request's narrowing, in the grid's order. Null where the
    // set could not be derived whole. An exclusion list that did not arrive counts as that, because
    // the set would then hold scenes the user excluded. A run monitors what it is handed, so an
    // excluded scene is never in the answer, also where the filter asks for the excluded ones.
    internal async Task<IReadOnlyList<string>?> NarrowedSceneIdsAsync(
        MissingPageRequest request, MissingPageContext context, CancellationToken ct)
    {
        if (await ReadAsync(request, context, ct).ConfigureAwait(false)
            is not { Refusal: MissingRefusalKind.None, Remaining: { } remaining })
        {
            return null;
        }

        return [.. InstanceCatalogueLogic
            .NarrowedInOrder(remaining, request.Sort, request.TitleSearch, request.Filters)
            .Select(scene => scene.ProviderSceneId)];
    }

    private static MissingRefusalKind RefusalFor(WhisparrAnswer catalogue)
        => catalogue switch
        {
            { NotFound: true } => MissingRefusalKind.EntityNotInWhisparr,
            { Outcome: WhisparrOutcome.TooLarge } => MissingRefusalKind.WhisparrCatalogueTooLarge,
            _ => MissingRefusalKind.WhisparrCatalogueNotRead,
        };
}
