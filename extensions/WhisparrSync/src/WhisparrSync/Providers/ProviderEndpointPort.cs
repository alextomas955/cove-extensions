using Cove.Core.Interfaces;
using WhisparrSync.Identity;

namespace WhisparrSync.Providers;

/// <summary>The metadata provider a catalogue is read from.</summary>
/// <remarks>
/// IdentityEndpoint is the configured spelling identity rows are written under, not the address the
/// provider's own API is served at.
/// </remarks>
internal sealed record ResolvedProvider(
    string IdentityEndpoint, string ApiKey, int MaxRequestsPerMinute);

// Nothing in the host applies MaxRequestsPerMinute to an outbound request, so it is a rate this
// product paces itself to.
internal sealed class ProviderEndpointPort(CoveConfiguration? config)
{
    // Matched on the source, not on the string: the host resolves an endpoint to a source by
    // registrable domain, so two spellings of one provider are one source.
    internal ResolvedProvider? Resolve(MetadataSource source)
    {
        var servers = config?.Scraping?.MetadataServers;
        if (servers is null || servers.Count == 0)
        {
            return null;
        }

        var identityEndpoint = IdentityEndpoint.Resolve(
            source, [.. servers.Select(server => server.Endpoint)]);

        var matched = servers.FirstOrDefault(
            server => EndpointMatchGuard.SameSource(server.Endpoint, identityEndpoint));

        return matched is null || string.IsNullOrWhiteSpace(matched.ApiKey)
            ? null
            : new ResolvedProvider(identityEndpoint, matched.ApiKey, matched.MaxRequestsPerMinute);
    }
}
