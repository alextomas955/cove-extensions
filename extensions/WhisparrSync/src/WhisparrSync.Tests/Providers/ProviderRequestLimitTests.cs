using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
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
        var handler = BodyRecordingHandler.Answering(
            HttpStatusCode.OK, """{"data":{"queryScenes":{"count":7,"scenes":[]}}}""");
        using var pacer = new ProviderPacer();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        Assert.Equal(7, await CountAsync(Ct));
        var second = CountAsync(caller.Token);

        Assert.False(second.IsCompleted);
        await caller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
        Assert.Single(handler.Requests);

        Task<int?> CountAsync(CancellationToken ct)
            => new StashDbCatalogue(
                new HttpClient(handler),
                new ProviderEndpointPort(config),
                new OptionsStore(new FakeStore(), NullLogger.Instance),
                pacer,
                NullLogger.Instance)
                .ReadCatalogueSizeAsync(new(WhisparrEntityKind.Studio, "a-studio"), ct);
    }
}
