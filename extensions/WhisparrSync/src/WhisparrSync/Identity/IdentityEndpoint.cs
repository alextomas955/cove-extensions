using WhisparrSync.Contracts;

namespace WhisparrSync.Identity;

// The endpoint an identity row is written under. Cove dedupes those rows by exact string but
// matches a source by its domain, so a second spelling of one source gains a second row on the next
// merge. The spelling configured in Cove therefore wins, and the standard address below is used
// only where there is none.
internal static class IdentityEndpoint
{
    internal const string StashDb = "https://stashdb.org/graphql";

    internal const string ThePornDb = "https://theporndb.net/graphql";

    internal static string Resolve(MetadataSource source, IReadOnlyList<string> configured)
    {
        var standard = StandardFor(source);
        return configured.FirstOrDefault(spelling => EndpointMatchGuard.SameSource(spelling, standard))
            ?? standard;
    }

    internal static string StandardFor(MetadataSource source)
        => source == MetadataSource.StashDb ? StashDb : ThePornDb;

    internal static bool Offers(string endpoint, string? remoteId, string namespaced)
        => EndpointMatchGuard.SameSource(endpoint, namespaced)
            && !string.IsNullOrWhiteSpace(remoteId);
}
