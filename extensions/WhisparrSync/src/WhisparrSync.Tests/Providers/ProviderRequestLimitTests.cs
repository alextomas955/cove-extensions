using System.Net;
using System.Net.Http.Headers;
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
        using var pacer = new ProviderPacer(TimeProvider.System);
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
        using var pacer = new ProviderPacer(TimeProvider.System);
        await StashDb(servers, config, pacer)
            .ReadCatalogueSizeAsync(new(WhisparrEntityKind.Studio, "a-studio"), Ct);

        // Shorter than the minute after which a shared limit would let it through.
        var counted = await ThePornDb(servers, config, pacer)
            .ReadCatalogueSizeAsync(new(WhisparrEntityKind.Studio, "1"), Ct)
            .WaitAsync(TimeSpan.FromSeconds(30), Ct);

        Assert.Equal(7, counted);
    }

    // StashDB takes sixty requests a minute from an app, whatever Cove is set to. Zero is no limit in Cove.
    [Theory]
    [InlineData(0)]
    [InlineData(240)]
    public async Task StashDbIsNeverAskedFasterThanItAllows(int configuredInCove)
    {
        const int inOneMinute = 60;
        var config = TestProviderCatalogues.Configured("https://stashdb.org/graphql");
        config.Scraping.MetadataServers[0].MaxRequestsPerMinute = configuredInCove;
        using var servers = new WhisparrDouble();
        using var pacer = new ProviderPacer(TimeProvider.System);
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var catalogue = StashDb(servers, config, pacer);
        for (var asked = 0; asked < inOneMinute; asked++)
        {
            await catalogue.ReadCatalogueSizeAsync(new(WhisparrEntityKind.Studio, "a-studio"), Ct);
        }

        var next = catalogue.ReadCatalogueSizeAsync(new(WhisparrEntityKind.Studio, "a-studio"), caller.Token);

        Assert.False(next.IsCompleted);
        await caller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next);
        Assert.Equal(inOneMinute, servers.Requests.Count);
    }

    // ThePornDB shuts out an install that asks more than it publishes, whatever Cove is set to.
    [Fact]
    public async Task ThePornDbIsNeverAskedFasterThanItPublishes()
    {
        const int inTenSeconds = 18;
        var config = TestProviderCatalogues.Configured("https://theporndb.net/graphql");
        using var servers = new WhisparrDouble();
        using var pacer = new ProviderPacer(TimeProvider.System);
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var catalogue = ThePornDb(servers, config, pacer);
        for (var asked = 0; asked < inTenSeconds; asked++)
        {
            await catalogue.ReadCatalogueSizeAsync(new(WhisparrEntityKind.Studio, "1"), Ct);
        }

        var next = catalogue.ReadCatalogueSizeAsync(new(WhisparrEntityKind.Studio, "1"), caller.Token);

        Assert.False(next.IsCompleted);
        await caller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next);
        Assert.Equal(inTenSeconds, servers.Requests.Count);
    }

    [Fact]
    public async Task AServerThatAsksForAWaitIsLeftAloneForItAndThenAskedAgain()
    {
        var config = TestProviderCatalogues.Configured("https://theporndb.net/graphql");
        var clock = new WaitsPassAtOnce();
        var sentAt = new List<DateTimeOffset>();
        using var servers = new WhisparrDouble { ProviderSceneCount = 7 };
        servers.Answering = _ =>
        {
            sentAt.Add(clock.GetUtcNow());
            return sentAt.Count == 1 ? AsksForAWaitOf(8) : null;
        };
        using var pacer = new ProviderPacer(clock);

        Assert.Equal(7, await ThePornDb(servers, config, pacer)
            .ReadCatalogueSizeAsync(new(WhisparrEntityKind.Studio, "1"), Ct));

        Assert.Equal(TimeSpan.FromSeconds(8), sentAt[1] - sentAt[0]);
    }

    // The user waits for the page, so it is answered without what the server would have added.
    [Fact]
    public async Task AWaitTooLongForAReaderIsNotWaitedForAndNothingIsSentUntilItIsOver()
    {
        var config = TestProviderCatalogues.Configured("https://theporndb.net/graphql");
        var clock = new MovableClock(DateTimeOffset.UnixEpoch);
        using var servers = new WhisparrDouble { ProviderSceneCount = 7 };
        servers.Answering = _ => AsksForAWaitOf(45);
        using var pacer = new ProviderPacer(clock);

        Assert.Null(await CountAsync());
        servers.Answering = _ => null;
        Assert.Null(await CountAsync());
        Assert.Single(servers.Requests);

        clock.Advance(TimeSpan.FromSeconds(45));
        Assert.Equal(7, await CountAsync());

        Task<int?> CountAsync()
            => ThePornDb(servers, config, pacer).ReadCatalogueSizeAsync(new(WhisparrEntityKind.Studio, "1"), Ct);
    }

    private static HttpResponseMessage AsksForAWaitOf(int seconds)
    {
        var refusal = WhisparrDouble.Json(HttpStatusCode.TooManyRequests, """{"message":"Too Many Attempts."}""");
        refusal.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
        return refusal;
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

    // Each wait ends as soon as it begins, and moves the clock by its length.
    private sealed class WaitsPassAtOnce : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UnixEpoch;

        public override DateTimeOffset GetUtcNow() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _now += dueTime;
            return System.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }
}
