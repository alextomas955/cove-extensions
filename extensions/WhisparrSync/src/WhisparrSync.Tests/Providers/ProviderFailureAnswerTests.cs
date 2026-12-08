using System.Net;
using Cove.Core.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Providers;

public sealed class ProviderFailureAnswerTests
{
    private const string StashDbSpelling = "https://stashdb.org/graphql";
    private const string ThePornDbSpelling = "https://theporndb.net/graphql";
    private const string SomeKey = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";

    private static readonly Dictionary<string, Func<HttpMessageHandler, IProviderCatalogue>>
        Shipped = new(StringComparer.Ordinal)
        {
            [StashDbCatalogue.ProviderName] = handler => new StashDbCatalogue(
                new HttpClient(handler) { BaseAddress = new Uri(StashDbSpelling) },
                new ProviderEndpointPort(Configured(StashDbSpelling)),
                new OptionsStore(new FakeStore()),
                new ProviderPacer(),
                NullLogger.Instance),
            [ThePornDbCatalogue.ProviderName] = handler => new ThePornDbCatalogue(
                new HttpClient(handler),
                new ProviderEndpointPort(Configured(ThePornDbSpelling)),
                new OptionsStore(new FakeStore()),
                new ProviderPacer(),
                NullLogger.Instance),
        };

    public static TheoryData<string> ShippedCatalogues => [.. Shipped.Keys];

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // No size rather than zero. The surface reads zero as a catalogue that lists nothing.
    [Theory]
    [MemberData(nameof(ShippedCatalogues))]
    public async Task NoShippedCatalogueAnswersASizeWhereTheProviderRefused(string provider)
    {
        var catalogue = Shipped[provider](
            BodyRecordingHandler.Answering(HttpStatusCode.Unauthorized, "{}"));

        Assert.Null(await catalogue.ReadCatalogueSizeAsync(TagPage(), TestCt));
    }

    private static ProviderCatalogueRequest TagPage()
        => new(WhisparrEntityKind.Tag, "70", 1, 40, null, null, new Dictionary<string, string>());

    private static CoveConfiguration Configured(string endpoint)
    {
        var config = new CoveConfiguration();
        config.Scraping.MetadataServers.Add(
            new MetadataServerInstance
            {
                Endpoint = endpoint,
                ApiKey = SomeKey,
                Name = endpoint,

                // Zero paces nothing, so no case waits on the limiter.
                MaxRequestsPerMinute = 0,
            });

        return config;
    }
}
