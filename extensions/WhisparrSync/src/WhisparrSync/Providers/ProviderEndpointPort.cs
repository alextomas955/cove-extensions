using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;

namespace WhisparrSync.Providers;

/// <summary>
/// <c>IdentityEndpoint</c> is the configured spelling that identity rows are written under, not the
/// address of the provider's API.
/// </summary>
internal sealed record ResolvedProvider(
    string IdentityEndpoint, string ApiKey, int MaxRequestsPerMinute);

// Cove's own pacing of a metadata server is internal to it, so this extension paces its requests in
// ProviderPacer.
internal sealed class ProviderEndpointPort(CoveConfiguration config)
{
    // Matched on the source, because two spellings of one provider are one source.
    internal ResolvedProvider? Resolve(MetadataSource source)
    {
        var servers = config.Scraping.MetadataServers;
        var identityEndpoint = IdentityEndpoint.Resolve(
            source, [.. servers.Select(server => server.Endpoint)]);

        var matched = servers.FirstOrDefault(
            server => EndpointMatchGuard.SameSource(server.Endpoint, identityEndpoint));

        return matched is null || string.IsNullOrWhiteSpace(matched.ApiKey)
            ? null
            : new ResolvedProvider(identityEndpoint, matched.ApiKey, matched.MaxRequestsPerMinute);
    }
}
