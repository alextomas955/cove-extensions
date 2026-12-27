using System.Diagnostics;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Providers;

namespace WhisparrSync.Missing;

// The identifier a source issued for one entity, or why there is none.
internal readonly record struct MissingIdentity(string? ProviderEntityId, MissingRefusalKind Refusal);

// Two exact name matches counts as no identifier: choosing between them would leave the answer to
// match order.
internal sealed class MissingIdentityResolver(
    EntityIdentityPort identities, ProviderCatalogueSource catalogues, EntityNamePort names)
{
    internal async Task<MissingIdentity> ResolveAsync(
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
            return new MissingIdentity(null, MissingRefusalKind.SeveralProviderIdsForEntity);
        }

        if (carried.Value is { Length: > 0 } held)
        {
            return new MissingIdentity(held, MissingRefusalKind.None);
        }

        var named = await names.ReadNameAsync(kind, coveId, ct).ConfigureAwait(false);
        if (named is not { Name.Length: > 0 })
        {
            return new MissingIdentity(null, MissingRefusalKind.NoProviderIdForEntity);
        }

        var found = await catalogues(source)
            .LookUpByNameAsync(kind, named.Name, named.Aliases, ct)
            .ConfigureAwait(false);

        return found.Outcome switch
        {
            ProviderLookupOutcome.Matched => new MissingIdentity(found.ProviderEntityId, MissingRefusalKind.None),
            ProviderLookupOutcome.Unmatched or ProviderLookupOutcome.Ambiguous
                => new MissingIdentity(null, MissingRefusalKind.NoProviderIdForEntity),
            ProviderLookupOutcome.NotReached => new MissingIdentity(null, MissingRefusalKind.ProviderUnreachable),
            ProviderLookupOutcome.KeyRefused => new MissingIdentity(null, MissingRefusalKind.ProviderRefusedKey),
            _ => throw new UnreachableException(),
        };
    }
}
