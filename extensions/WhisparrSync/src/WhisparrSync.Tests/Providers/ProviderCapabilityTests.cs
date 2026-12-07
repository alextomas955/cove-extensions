using System.Net;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Identity;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Providers;

// What each source can be asked for, read off the source rather than off a table beside it. A
// capability one holds and the other does not is a member that answers, or a role the type does not
// implement.
public sealed class ProviderCapabilityTests
{
    private const string SomeKey = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";

    // ThePornDB's ordering vocabulary declares no title value and refuses one it does not declare.
    // A year is two bounds, and StashDB's scene query carries one date criterion with no inclusive
    // modifier, so a year is not expressible on it.
    [Fact]
    public void EachSourceOffersTheOrderingsItsOwnVocabularyDeclares()
    {
        Assert.DoesNotContain(
            ThePornDb().Sorts,
            sort => sort.Label.Contains("Title", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(
            StashDb().Sorts,
            sort => sort.Label.Contains("Title", StringComparison.OrdinalIgnoreCase));
    }

    // ThePornDB's scene route carries a picture beside the row Cove stores. StashDB was measured for
    // no single-scene read, so it implements no cover role and a page leaves its cards as composed.
    [Fact]
    public void OnlyThePornDbReadsASceneCover()
    {
        Assert.IsAssignableFrom<IReadsSceneCover>(ThePornDb());
        Assert.IsNotAssignableFrom<IReadsSceneCover>(StashDb());
    }

    // The instance names the source it reads, and the catalogue a page is composed from follows it.
    [Theory]
    [InlineData(MetadataSource.StashDb, "StashDB")]
    [InlineData(MetadataSource.ThePornDb, "ThePornDB")]
    public void TheChosenCatalogueIsTheSourceTheInstanceReads(MetadataSource source, string named)
    {
        var services = new ServiceCollection();
        services.AddSingleton(Configured("https://stashdb.org/graphql"));
        services.AddScoped(_ => new OptionsStore(new FakeStore()));
        services.AddMissingProviders();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.Equal(
            named,
            scope.ServiceProvider.GetRequiredService<ProviderCatalogueSource>()(source).ProviderName);
    }

    private static CoveConfiguration Configured(string endpoint)
    {
        var config = new CoveConfiguration();
        config.Scraping.MetadataServers.Add(
            new MetadataServerInstance
            {
                Endpoint = endpoint,
                ApiKey = SomeKey,
                Name = "provider",
                MaxRequestsPerMinute = 0,
            });

        return config;
    }

    private static StashDbCatalogue StashDb()
        => new(
            new HttpClient(BodyRecordingHandler.Answering(HttpStatusCode.OK, "{}")),
            new ProviderEndpointPort(Configured("https://stashdb.org/graphql")),
            new OptionsStore(new FakeStore()),
            new ProviderPacer(),
            NullLogger.Instance);

    private static ThePornDbCatalogue ThePornDb()
        => new(
            new HttpClient(BodyRecordingHandler.Answering(HttpStatusCode.OK, "{}")),
            new ProviderEndpointPort(Configured("https://theporndb.net/graphql")),
            new OptionsStore(new FakeStore()),
            new ProviderPacer(),
            NullLogger.Instance);
}
