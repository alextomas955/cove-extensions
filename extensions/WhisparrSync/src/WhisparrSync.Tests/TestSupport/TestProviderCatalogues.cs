using Cove.Core.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Options;
using WhisparrSync.Providers;

namespace WhisparrSync.Tests.TestSupport;

internal static class TestProviderCatalogues
{
    // One metadata server, as the host configuration holds it.
    internal static CoveConfiguration Configured(string endpoint, string apiKey = WhisparrDouble.ApiKey)
    {
        var config = new CoveConfiguration();
        config.Scraping.MetadataServers.Add(
            new MetadataServerInstance
            {
                Endpoint = endpoint,
                ApiKey = apiKey,
                Name = "provider",

                // Zero paces nothing, so no case waits on the limiter.
                MaxRequestsPerMinute = 0,
            });

        return config;
    }

    internal static StashDbCatalogue StashDbCatalogueOver(HttpClient http, string endpoint)
        => new(
            http,
            new ProviderEndpointPort(Configured(endpoint)),
            new OptionsStore(new FakeStore(), NullLogger.Instance),
            new ProviderPacer(),
            NullLogger.Instance);

    internal static ThePornDbCatalogue ThePornDbCatalogueOver(
        HttpClient http, string endpoint, string apiKey = WhisparrDouble.ApiKey)
        => new(
            http,
            new ProviderEndpointPort(Configured(endpoint, apiKey)),
            new OptionsStore(new FakeStore(), NullLogger.Instance),
            new ProviderPacer(),
            NullLogger.Instance);
}
