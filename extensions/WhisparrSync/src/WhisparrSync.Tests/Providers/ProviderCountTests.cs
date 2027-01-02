using System.IO.Pipelines;
using System.Net;
using WhisparrSync.Contracts;
using WhisparrSync.Providers;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Providers;

public sealed class ProviderCountTests
{
    private const string Id = "44444444-4444-4444-8444-444444444444";

    // StashDB puts the scenes of a studio's children under each child, and answers its count for the
    // studio alone where it is asked this way.
    [Theory]
    [InlineData(WhisparrEntityKind.Studio, "studios", ExampleLibrary.Studio)]
    [InlineData(WhisparrEntityKind.Performer, "performers", ExampleLibrary.Performer)]
    public async Task StashDbIsAskedForTheScenesOfTheEntityCoveNames(
        WhisparrEntityKind kind, string scope, string id)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.ProviderSceneCount = 3941;

        var page = await ReadAsync(host, kind);

        Assert.Equal(("StashDB", 3941), (page.ProviderName, page.ProviderCatalogueCount));
        var asked = Assert.Single(host.Whisparr.Requests, sent => sent.Address.Host == "stashdb.org");
        Assert.Equal("https://stashdb.org/graphql", asked.Address.AbsoluteUri);
        Assert.Equal("WhisparrSync (Cove extension)", asked.UserAgent);
        Assert.Equal(
            $$$"""{"page":1,"per_page":1,"sort":"DATE","direction":"DESC","{{{scope}}}":{"value":["{{{id}}}"],"modifier":"INCLUDES"}}""",
            asked.Json!["variables"]!["input"]!.ToJsonString());
    }

    // ThePornDB counts by a number, and Cove stores the other identifier.
    [Theory]
    [InlineData(WhisparrEntityKind.Studio, "sites", "site_id")]
    [InlineData(WhisparrEntityKind.Performer, "performers", "performer_id")]
    public async Task ThePornDbIsAskedForTheScenesUnderItsOwnNumber(
        WhisparrEntityKind kind, string route, string scope)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.TakeScenesFromThePornDb();
        host.Whisparr.ProvidersKnow(kind, "Example", Id);
        host.Whisparr.ProviderSceneCount = 272;
        await host.Library.AddAsync(Route(kind), Id, "theporndb.net/graphql");
        host.Whisparr.Holds(Route(kind), Id);

        var page = await ReadAsync(host, kind);

        Assert.Equal(("ThePornDB", 272), (page.ProviderName, page.ProviderCatalogueCount));
        var asked = host.Whisparr.Requests.Where(sent => sent.Address.Host == "api.theporndb.net").ToList();
        Assert.Equal(
            [
                $"https://api.theporndb.net/{route}/{Id}",
                $"https://api.theporndb.net/scenes?page=1&per_page=1&orderBy=recently_released&{scope}=900000",
            ],
            asked.Select(sent => sent.Address.AbsoluteUri));
        Assert.All(asked, sent => Assert.Equal("WhisparrSync (Cove extension)", sent.UserAgent));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AProviderThatListsNoneIsStatedAsZero(bool fromThePornDb)
    {
        await using var host = await StartAsync(fromThePornDb);
        host.Whisparr.ProviderSceneCount = 0;

        Assert.Equal(0, (await ReadAsync(host, WhisparrEntityKind.Studio)).ProviderCatalogueCount);
    }

    // An answer that names no total says nothing about how many there are.
    [Theory]
    [InlineData(false, """{"data":{"queryScenes":{}}}""")]
    [InlineData(false, """{"data":{"queryScenes":{"count":null}}}""")]
    [InlineData(false, """{"data":{"queryScenes":null}}""")]
    [InlineData(false, """{"data":{"queryScenes":{"count":3000000000}}}""")]
    [InlineData(false, "[]")]
    [InlineData(false, "null")]
    [InlineData(true, """{"data":[]}""")]
    [InlineData(true, """{"data":[],"meta":{"total":null}}""")]
    [InlineData(true, """{"data":[],"meta":{"total":12.5}}""")]
    public async Task AProviderThatGivesNoTotalStatesNoCount(bool fromThePornDb, string answer)
    {
        await using var host = await StartAsync(fromThePornDb);
        host.Whisparr.Answering = sent => AsksForACount(sent) ? WhisparrDouble.Json(HttpStatusCode.OK, answer) : null;

        var page = await ReadAsync(host, WhisparrEntityKind.Studio);

        Assert.Equal(MissingRefusalKind.None, page.Refusal);
        Assert.Null(page.ProviderCatalogueCount);
    }

    [Fact]
    public async Task AnEntityWhoseNumberCannotBeReadIsNotAskedForACount()
    {
        await using var host = await StartAsync(fromThePornDb: true);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "/sites/" + Id)
            ? WhisparrDouble.Json(HttpStatusCode.OK, """{"data":{"id":12.5}}""")
            : null;

        var page = await ReadAsync(host, WhisparrEntityKind.Studio);

        Assert.Equal(MissingRefusalKind.None, page.Refusal);
        Assert.Null(page.ProviderCatalogueCount);
        Assert.DoesNotContain(host.Whisparr.Requests, AsksForACount);
    }

    // The body is the one ThePornDB sends with its rate limit. In an answer that succeeded it is a
    // refusal.
    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task AFailureThatPassesIsAskedOnceMore(HttpStatusCode status)
    {
        Assert.Equal(2, await AskedForACountAnsweredWithAsync(false, status, """{"message":"Too Many Attempts."}"""));
        Assert.Equal(2, await AskedForACountAnsweredWithAsync(true, status, """{"message":"Too Many Attempts."}"""));
    }

    // Both providers can state a refusal inside a success.
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{}")]
    [InlineData(HttpStatusCode.Forbidden, "{}")]
    [InlineData(HttpStatusCode.NotFound, "{}")]
    [InlineData(HttpStatusCode.UnprocessableEntity, """{"message":"The year field must be a number."}""")]
    [InlineData(HttpStatusCode.OK, """{"message":"Unauthenticated.","errors":[{"message":"not authorized"}],"data":null}""")]
    public async Task ARefusalIsNotAskedForAgain(HttpStatusCode status, string answer)
    {
        Assert.Equal(1, await AskedForACountAnsweredWithAsync(false, status, answer));
        Assert.Equal(1, await AskedForACountAnsweredWithAsync(true, status, answer));
    }

    // One line for each attempt, so the log tells a provider nobody can read from one that lists none.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAnswerThatCannotBeReadIsAskedForOnceMoreAndLoggedEachTime(bool fromThePornDb)
    {
        (Func<HttpResponseMessage> Answer, string Logged)[] unreadable =
        [
            (() => WhisparrDouble.Json(HttpStatusCode.OK, "not json"), "was not JSON"),
            (() => WhisparrDouble.TooLong(), "was larger than"),
            (() => WhisparrDouble.InAnUnknownCharacterSet(), "(InvalidOperationException"),
            (WhisparrDouble.CutShort, "(HttpRequestException caused by IOException)"),
            (WhisparrDouble.Lost, "(HttpRequestException)"),
        ];
        foreach (var (answer, logged) in unreadable)
        {
            await using var host = await StartAsync(fromThePornDb);
            host.Whisparr.Answering = sent => AsksForACount(sent) ? answer() : null;

            var page = await ReadAsync(host, WhisparrEntityKind.Studio);

            Assert.Equal(MissingRefusalKind.None, page.Refusal);
            Assert.Null(page.ProviderCatalogueCount);
            Assert.Equal(2, host.Whisparr.Requests.Count(AsksForACount));
            var lines = host.Log.Lines
                .Select(line => line.Message)
                .Where(line => line.Contains(page.ProviderName!, StringComparison.Ordinal))
                .ToList();
            Assert.Equal(2, lines.Count);
            Assert.All(lines, line => Assert.Contains(logged, line, StringComparison.Ordinal));
        }
    }

    // The client's own limit ends with the headers, and the page would wait for the rest without an end.
    [Fact]
    public async Task ACountThatStallsAfterItsHeadersIsGivenUpOnInTheTimeOfItsRequest()
    {
        using var stashDb = new WhisparrDouble
        {
            Answering = _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new Pipe().Reader.AsStream()),
            },
        };
        using var http = new HttpClient(stashDb) { Timeout = TimeSpan.FromMilliseconds(100) };

        Assert.Null(await TestProviderCatalogues.StashDbCatalogueOver(http, "https://stashdb.org/graphql")
            .ReadCatalogueSizeAsync(
                new ProviderCatalogueRequest(WhisparrEntityKind.Studio, Id), TestContext.Current.CancellationToken)
            .WaitAsync(WhisparrSyncHost.Budget, TestContext.Current.CancellationToken));
        Assert.Equal(2, stashDb.Requests.Count);
    }

    // An address reaches the log of each proxy on the way. A header does not.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AProviderThatRefusesTheKeyStatesNoCount(bool fromThePornDb)
    {
        await using var host = await StartAsync(fromThePornDb);
        host.Configuration.Scraping.MetadataServers.Single().ApiKey = "another-key";
        host.Whisparr.ProviderSceneCount = 7;

        Assert.Null((await ReadAsync(host, WhisparrEntityKind.Studio)).ProviderCatalogueCount);
        Assert.Contains(host.Whisparr.Requests, sent => sent.ApiKey == "another-key");
        Assert.DoesNotContain(
            host.Whisparr.Requests,
            sent => sent.Address.AbsoluteUri.Contains("another-key", StringComparison.Ordinal));
    }

    // Everything else is answered by a recording, so only this shows a member ThePornDB no longer
    // takes.
    [Fact]
    public async Task ALiveStudioCatalogueIsSizedWhereACredentialIsPresent()
    {
        var key = Environment.GetEnvironmentVariable("THEPORNDB_API_KEY");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(key), "THEPORNDB_API_KEY is not set");

        var catalogue = TestProviderCatalogues.ThePornDbCatalogueOver(
            new HttpClient { Timeout = WhisparrTransport.RequestTimeout }, "https://theporndb.net/graphql", key!);

        Assert.True(await catalogue.ReadCatalogueSizeAsync(
            new ProviderCatalogueRequest(WhisparrEntityKind.Studio, "e3b61b3e-0c20-4bea-9441-b88430ed6317"),
            TestContext.Current.CancellationToken) > 0);
    }

    // A studio both providers know, so only the count can fail.
    private static async Task<WhisparrSyncHost> StartAsync(bool fromThePornDb)
    {
        var host = await WhisparrSyncHost.StartAsync();
        if (fromThePornDb)
        {
            host.TakeScenesFromThePornDb();
        }

        host.Whisparr.ProvidersKnow(WhisparrEntityKind.Studio, "Example", Id);
        await host.Library.StudioAsync(
            Id, fromThePornDb ? "theporndb.net/graphql" : LibrarySeed.StashDb);
        host.Whisparr.HoldsStudio(Id);
        return host;
    }

    private static async Task<int> AskedForACountAnsweredWithAsync(
        bool fromThePornDb, HttpStatusCode status, string answer)
    {
        await using var host = await StartAsync(fromThePornDb);
        host.Whisparr.Answering = sent => AsksForACount(sent) ? WhisparrDouble.Json(status, answer) : null;

        var page = await ReadAsync(host, WhisparrEntityKind.Studio);

        Assert.Equal(MissingRefusalKind.None, page.Refusal);
        Assert.Null(page.ProviderCatalogueCount);
        return host.Whisparr.Requests.Count(AsksForACount);
    }

    private static bool AsksForACount(SentRequest sent)
        => sent.Address.Host == "stashdb.org" || sent.Is(HttpMethod.Get, "/scenes");

    private static Task<MissingPageView> ReadAsync(WhisparrSyncHost host, WhisparrEntityKind kind)
        => host.MissingPageAsync(Route(kind));

    private static string Route(WhisparrEntityKind kind) => kind.ToString().ToLowerInvariant();
}
