using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

// The entity's missing set before any narrowing or paging. Remaining is null where a refusal left
// no set, which is not the same as an empty one. A set answered beside a refusal is one the refusal
// says something about.
//
// Listed is how many scenes Whisparr lists. Excluded holds the ones its exclusion list took out of
// the ones the library does not hold, and is null where that list was not read.
internal sealed record MissingSet(
    List<WhisparrCatalogueScene>? Remaining,
    MissingRefusalKind Refusal,
    int Listed = 0,
    IReadOnlyList<WhisparrCatalogueScene>? Excluded = null,
    ResolvedProvider? Provider = null,
    string? ProviderEntityId = null);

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

        var remaining = await RemainingAsync(
            request.Kind, providerEntityId, provider, context, ct).ConfigureAwait(false);

        return remaining with { Provider = provider, ProviderEntityId = providerEntityId };
    }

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

        // Whisparr narrows its exclusion list by one identifier at most, so the whole list is read
        // and reduced to this set's identifiers as it arrives.
        var excluded = await context.Instance
            .ReduceExclusionsAsync([.. missing.Select(scene => scene.ProviderSceneId)], ct)
            .ConfigureAwait(false);

        // The set is answered without the subtraction, under the refusal that says so. The scenes
        // the user excluded are back in it, and the page states that.
        if (excluded.Value is not { } named)
        {
            return new MissingSet(
                missing, MissingRefusalKind.WhisparrExclusionsNotRead, scenes.Count);
        }

        var byExclusion = missing.ToLookup(scene => named.Contains(scene.ProviderSceneId));
        return new MissingSet(
            [.. byExclusion[false]], MissingRefusalKind.None, scenes.Count, [.. byExclusion[true]]);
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

    // True where Whisparr is not reading the entity's scenes in and the source counts more than it
    // lists, or answered no count. The source is asked last, because its requests are paced.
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
