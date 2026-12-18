using Cove.Core.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Identity;
using WhisparrSync.Options;
using WhisparrSync.Providers;

namespace WhisparrSync.Tests.TestSupport;

internal static class TestProviderCatalogues
{
    private const string SomeKey = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";

    // Production chooses by the source the instance reads. A case that names its catalogue outright
    // answers that one whatever source it is asked for, so what the case drives is the catalogue it
    // supplied.
    internal static ProviderCatalogueSource Naming(IProviderCatalogue catalogue)
        => _ => catalogue;

    // One metadata server, as the host configuration holds it.
    internal static CoveConfiguration Configured(string endpoint, string apiKey = SomeKey)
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

    // A metadata server for every source, so the ingest holds nothing.
    internal static ProviderEndpointPort EverySource()
    {
        var config = Configured(IdentityEndpoint.StashDb);
        config.Scraping.MetadataServers.AddRange(
            Configured(IdentityEndpoint.ThePornDb).Scraping.MetadataServers);
        return new ProviderEndpointPort(config);
    }

    internal static StashDbCatalogue StashDbCatalogueOver(
        HttpClient http, string endpoint, ILogger? log = null)
        => new(
            http,
            new ProviderEndpointPort(Configured(endpoint)),
            new OptionsStore(new FakeStore(), NullLogger.Instance),
            new ProviderPacer(),
            log ?? NullLogger.Instance);

    internal static ThePornDbCatalogue ThePornDbCatalogueOver(
        HttpClient http, string endpoint, string apiKey = SomeKey, ILogger? log = null)
        => new(
            http,
            new ProviderEndpointPort(Configured(endpoint, apiKey)),
            new OptionsStore(new FakeStore(), NullLogger.Instance),
            new ProviderPacer(),
            log ?? NullLogger.Instance);
}
