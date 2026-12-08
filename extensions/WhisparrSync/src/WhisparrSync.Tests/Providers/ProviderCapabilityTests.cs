using System.Net;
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
        services.AddSingleton(TestProviderCatalogues.Configured("https://stashdb.org/graphql"));
        services.AddScoped(_ => new OptionsStore(new FakeStore(), NullLogger.Instance));
        services.AddMissingProviders();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.Equal(
            named,
            scope.ServiceProvider.GetRequiredService<ProviderCatalogueSource>()(source).ProviderName);
    }

    private static StashDbCatalogue StashDb()
        => TestProviderCatalogues.StashDbCatalogueOver(
            new HttpClient(BodyRecordingHandler.Answering(HttpStatusCode.OK, "{}")),
            "https://stashdb.org/graphql");

    private static ThePornDbCatalogue ThePornDb()
        => TestProviderCatalogues.ThePornDbCatalogueOver(
            new HttpClient(BodyRecordingHandler.Answering(HttpStatusCode.OK, "{}")),
            "https://theporndb.net/graphql");
}
