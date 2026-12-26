using WhisparrSync.Contracts;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

// The entity's missing set before any narrowing or paging. Remaining is null under a refusal that
// left no set at all, which is distinct from an empty one: an empty set is the instance listing a
// catalogue this reader is missing none of. A set answered beside a refusal is one the refusal
// says something about rather than one it withheld.
//
// Listed is how many scenes the instance lists, and Excluded how many its exclusion list took out
// of the ones the library does not hold. Provider and ProviderEntityId are what the set was read
// with, and are set wherever Remaining is.
internal sealed record MissingSet(
    List<WhisparrCatalogueScene>? Remaining,
    MissingRefusalKind Refusal,
    int Listed = 0,
    int Excluded = 0,
    ResolvedProvider? Provider = null,
    string? ProviderEntityId = null);

/// <summary>Reads which scenes of one studio or performer the library is missing.</summary>
// The owned scenes and the exclusions are subtracted over the instance's whole catalogue before it is
// paged, so a page inside the range is full and nothing is fetched to fill one.
internal sealed class MissingSetReader(
    MissingIdentityResolver identities,
    ProviderCatalogueSource catalogues,
    OwnedScenePort owned,
    InstanceCatalogueCache cache)
{
    // One query's worth of identifiers. The whole catalogue is asked about, so it travels in
    // batches rather than as one parameter list whose length is the entity's catalogue.
    private const int OwnedQueryBatch = 500;

    // The page, the count and the monitor-all set pass the same gates before the set is derived, so
    // a gate cannot apply to one of them and not the others.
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
        var derived = await ReadAsync(request, context, ct)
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
