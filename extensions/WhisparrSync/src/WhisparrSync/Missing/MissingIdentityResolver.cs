using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Monitoring;
using WhisparrSync.Providers;

namespace WhisparrSync.Missing;

// Two exact name matches counts as no identifier: choosing between them would leave the answer to
// match order.
internal sealed class MissingIdentityResolver(
    EntityIdentityPort identities, ProviderCatalogueSource catalogues, EntityNamePort names)
{
    internal async Task<ProviderIdentityLookup> ResolveAsync(
        WhisparrEntityKind kind,
        int coveId,
        MetadataSource source,
        CancellationToken ct)
    {
        var carried = await identities
            .ResolveAsync(kind, coveId, source, ct)
            .ConfigureAwait(false);

        if (carried.Refusal.Kind == MonitorRefusalKind.SeveralIdentitiesInThisNamespace)
        {
            return ProviderIdentityLookup.Ambiguous;
        }

        if (carried.Value is { Length: > 0 } held)
        {
            return ProviderIdentityLookup.Matched(held);
        }

        var named = await names.ReadNameAsync(kind, coveId, ct).ConfigureAwait(false);
        if (named is not { Name.Length: > 0 })
        {
            return ProviderIdentityLookup.Unmatched;
        }

        return await catalogues(source)
            .LookUpByNameAsync(kind, named.Name, named.Aliases, ct)
            .ConfigureAwait(false);
    }
}
