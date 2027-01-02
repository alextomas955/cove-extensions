using Cove.Core.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Providers;

namespace WhisparrSync.Tests.TestSupport;

internal static class TestProviderCatalogues
{
    internal static CoveConfiguration Configured(string endpoint, string apiKey = WhisparrDouble.ApiKey)
    {
        var config = new CoveConfiguration();
        config.Scraping.MetadataServers.Add(
            new MetadataServerInstance
            {
                Endpoint = endpoint,
                ApiKey = apiKey,
                Name = "provider",

                // Zero leaves only the limits that the providers publish.
                MaxRequestsPerMinute = 0,
            });

        return config;
    }

    internal static StashDbCatalogue StashDbCatalogueOver(HttpClient http, string endpoint)
        => new(
            http,
            new ProviderEndpointPort(Configured(endpoint)),
            new ProviderPacer(TimeProvider.System),
            NullLogger<StashDbCatalogue>.Instance);

    internal static ThePornDbCatalogue ThePornDbCatalogueOver(
        HttpClient http, string endpoint, string apiKey = WhisparrDouble.ApiKey)
        => new(
            http,
            new ProviderEndpointPort(Configured(endpoint, apiKey)),
            new ProviderPacer(TimeProvider.System),
            NullLogger<ThePornDbCatalogue>.Instance);
}
