using Cove.Core.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Providers;

// Cove holds, for each metadata server, how many requests a minute it takes.
public sealed class ProviderRequestLimitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Two requests of one page come from two scopes, which share the limit.
    [Fact]
    public async Task ARequestPastTheLimitOfTheServerIsNotSentAndStopsWithItsCaller()
    {
        var config = TestProviderCatalogues.Configured("https://stashdb.org/graphql");
        config.Scraping.MetadataServers[0].MaxRequestsPerMinute = 1;
        using var stashDb = new WhisparrDouble { ProviderSceneCount = 7 };
        using var pacer = new ProviderPacer();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        Assert.Equal(7, await CountAsync(Ct));
        var second = CountAsync(caller.Token);

        Assert.False(second.IsCompleted);
        await caller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
        Assert.Single(stashDb.Requests);

        Task<int?> CountAsync(CancellationToken ct)
            => StashDb(stashDb, config, pacer)
                .ReadCatalogueSizeAsync(new(WhisparrEntityKind.Studio, "a-studio"), ct);
    }

    [Fact]
    public async Task TwoServersWithTheSameLimitEachHaveTheirOwn()
    {
        var config = TestProviderCatalogues.Configured("https://stashdb.org/graphql");
        config.Scraping.MetadataServers.AddRange(
            TestProviderCatalogues.Configured("https://theporndb.net/graphql").Scraping.MetadataServers);
        config.Scraping.MetadataServers.ForEach(server => server.MaxRequestsPerMinute = 1);
        using var servers = new WhisparrDouble { ProviderSceneCount = 7 };
        using var pacer = new ProviderPacer();
        await StashDb(servers, config, pacer)
            .ReadCatalogueSizeAsync(new(WhisparrEntityKind.Studio, "a-studio"), Ct);

        // Shorter than the minute after which a shared limit would let it through.
        var counted = await ThePornDb(servers, config, pacer)
            .ReadCatalogueSizeAsync(new(WhisparrEntityKind.Studio, "1"), Ct)
            .WaitAsync(TimeSpan.FromSeconds(30), Ct);

        Assert.Equal(7, counted);
    }

    private static StashDbCatalogue StashDb(WhisparrDouble servers, CoveConfiguration config, ProviderPacer pacer)
        => new(
            new HttpClient(servers),
            new ProviderEndpointPort(config),
            pacer,
            NullLogger<StashDbCatalogue>.Instance);

    private static ThePornDbCatalogue ThePornDb(WhisparrDouble servers, CoveConfiguration config, ProviderPacer pacer)
        => new(
            new HttpClient(servers),
            new ProviderEndpointPort(config),
            pacer,
            NullLogger<ThePornDbCatalogue>.Instance);
}
