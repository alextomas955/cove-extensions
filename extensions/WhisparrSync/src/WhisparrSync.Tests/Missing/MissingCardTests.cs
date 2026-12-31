using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Missing;

public sealed class MissingCardTests
{
    private const string Picture = "https://pictures.example/";

    // The state, the download and the link are read from the scene's own row in Whisparr.
    [Fact]
    public async Task ACardSaysWhatWhisparrSaysOfItsScene()
    {
        await using var host = await StartAsync();
        var scene = Hold(host, "a", date: "2024-06-01");
        scene["images"] = new JsonArray(new JsonObject { ["url"] = "/MediaCover/1/poster.jpg", ["remoteUrl"] = Picture + "a" });
        scene["performerForeignIds"] = new JsonArray("p-1");
        scene["performerNames"] = new JsonArray("Ada Byron");
        Hold(host, "b", date: "2020-01-01")["monitored"] = false;
        host.Whisparr.Queue.Add(new JsonObject
        {
            ["movieId"] = scene["id"]!.GetValue<int>(),
            ["status"] = "downloading",
            ["size"] = 1000,
            ["sizeleft"] = 550,
        });

        var page = await host.MissingPageAsync();

        Assert.Equivalent(
            new MissingCard(
                "a",
                "Scene a",
                "2024-06-01",
                Picture + "a",
                "https://stashdb.org/scenes/a",
                "Example Studio",
                "An invented scene.",
                [new MissingPerformerChip("p-1", "Ada Byron")],
                WhisparrEntityState.Monitored,
                NotReleasedYet: false,
                [new SceneDownload(SceneDownloadStage.Downloading, 45, CanBeRemoved: true)],
                "http://whisparr:6969/movie/a"),
            page.Cards[0],
            strict: true);
        Assert.Equal(
            ("b", WhisparrEntityState.Unmonitored, 0),
            (page.Cards[1].ProviderSceneId, page.Cards[1].State, page.Cards[1].Downloads.Count));
    }

    // A scene that comes out today can be found today.
    [Fact]
    public async Task OnlyAReleaseDateAfterTodayIsNotReleasedYet()
    {
        await using var host = await StartAsync(
            clock: new MovableClock(new DateTimeOffset(2024, 6, 1, 23, 59, 0, TimeSpan.Zero)));
        Hold(host, "tomorrow", "2024-06-02");
        Hold(host, "today", "2024-06-01");
        Hold(host, "yesterday", "2024-05-31");
        Hold(host, "undated")["releaseDate"] = null;

        Assert.Equal(
            [("tomorrow", true), ("today", false), ("yesterday", false), ("undated", false)],
            (await host.MissingPageAsync()).Cards.Select(card => (card.ProviderSceneId, card.NotReleasedYet)));
    }

    // Whisparr's own text can hold a path on its disk.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhisparrsReasonIsOnlyForAnAccountThatMayReadFiles(bool mayReadFiles)
    {
        const string Reason = "Access to '/media/x' is denied.";
        await using var host = await StartAsync();
        host.Whisparr.Queue.Add(WhisparrDouble.Blocked(Hold(host, "a")["id"]!.GetValue<int>(), Reason));
        host.Caller = WhisparrSyncHost.CallerHolding(
            mayReadFiles ? [Permissions.VideosRead, Permissions.FilesRead] : [Permissions.VideosRead]);

        var page = await host.MissingPageAsync();

        Assert.Equal(
            new SceneDownload(SceneDownloadStage.ImportBlocked, null, mayReadFiles ? Reason : null, NeedsADecision: true),
            Assert.Single(Assert.Single(page.Cards).Downloads));
    }

    // The queue is read again for each page, for the scenes on that page alone.
    [Fact]
    public async Task OnlyTheScenesOfThePageAreLookedForInTheQueue()
    {
        await using var host = await StartAsync();
        var shown = Hold(host, "a", date: "2024-06-01")["id"]!;
        Hold(host, "b", date: "2020-01-01");

        await host.MissingPageAsync(query: "?perPage=1");

        Assert.Equal(
            $"/api/v5/queue/details?movieId={shown}",
            Assert.Single(host.Whisparr.Requests, AsksTheQueue).Address.PathAndQuery);
    }

    [Fact]
    public async Task AQueueThatDidNotAnswerLeavesThePageWhole()
    {
        await using var host = await StartAsync();
        Hold(host, "a");
        host.Whisparr.Answering = sent
            => AsksTheQueue(sent) ? WhisparrDouble.Lost() : null;

        var page = await host.MissingPageAsync();

        Assert.Equal(MissingRefusalKind.None, page.Refusal);
        Assert.Empty(Assert.Single(page.Cards).Downloads);
    }

    // Whisparr serves its own pages below the path its API is reached at, unless the user stated
    // another address for them.
    [Theory]
    [InlineData("", "http://whisparr:6969/whisparr/movie/a")]
    [InlineData("https://whisparr.example.net", "https://whisparr.example.net/movie/a")]
    public async Task TheLinkToWhisparrIsBuiltOnTheAddressABrowserReaches(string webAddress, string link)
    {
        await using var host = await StartAsync();
        Hold(host, "a");
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with { WhisparrWebAddress = webAddress });
        await host.MoveConnectionAsync(WhisparrDouble.Address + "/whisparr/");
        host.Whisparr.AnswersBelowAnyPath();

        Assert.Equal(link, Assert.Single((await host.MissingPageAsync()).Cards).WhisparrUrl);
    }

    [Fact]
    public async Task ACardWithNoPictureInWhisparrTakesTheOneOfThePornDb()
    {
        await using var host = await StartAsync(fromThePornDb: true);
        Hold(host, "a", "2024-03-01")["images"] = new JsonArray(new JsonObject { ["remoteUrl"] = Picture + "whisparr" });
        Hold(host, "b", "2024-02-01");
        Hold(host, "c", "2024-01-01");
        host.Whisparr.ThePornDbScenes["a"] = new JsonObject { ["poster"] = Picture + "a" };
        host.Whisparr.ThePornDbScenes["b"] = new JsonObject { ["poster"] = Picture + "b" };

        var page = await host.MissingPageAsync();

        Assert.Equal((MissingRefusalKind.None, "ThePornDB"), (page.Refusal, page.ProviderName));
        Assert.Equal([Picture + "whisparr", Picture + "b", null], page.Cards.Select(card => card.CoverUrl));
        Assert.Equal(["/scenes/b", "/scenes/c"], PicturesAskedFor(host).Order());
    }

    // The user corrects the key in Cove and turns back to the page.
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task APictureThatWasNotReadIsAskedForAgain(HttpStatusCode failure)
    {
        await using var host = await StartAsync(fromThePornDb: true);
        Hold(host, "a");
        host.Whisparr.ThePornDbScenes["a"] = new JsonObject { ["poster"] = Picture + "a" };
        host.Whisparr.Answering = sent => sent.Route == "/scenes/a" ? WhisparrDouble.Json(failure, "{}") : null;
        Assert.Null(Assert.Single((await host.MissingPageAsync()).Cards).CoverUrl);

        host.Whisparr.Answering = null;

        Assert.Equal(Picture + "a", Assert.Single((await host.MissingPageAsync()).Cards).CoverUrl);
    }

    // ThePornDB takes few requests at once, and each picture is one. The count beside the cards takes two.
    [Theory]
    [InlineData(5, 5)]
    [InlineData(60, 16)]
    public async Task ThePageAsksForNoMorePicturesThanItShowsOrThanThePornDbTakesAtOnce(int perPage, int pictures)
    {
        await using var host = await StartAsync(fromThePornDb: true);
        for (var at = 0; at < 60; at++)
        {
            Hold(host, $"{at:00}", $"2024-01-01");
        }

        var page = await host.MissingPageAsync(query: $"?perPage={perPage}");

        Assert.Equal((perPage, 60), (page.Cards.Count, page.CatalogueSize));
        Assert.Equal(
            page.Cards.Take(pictures).Select(card => "/scenes/" + card.ProviderSceneId),
            PicturesAskedFor(host).Order());
    }

    // StashDB gives no picture for a scene, so it is asked for the count alone.
    [Fact]
    public async Task StashDbIsNotAskedForAPicture()
    {
        await using var host = await StartAsync();
        Hold(host, "a");

        Assert.Null(Assert.Single((await host.MissingPageAsync()).Cards).CoverUrl);

        Assert.Single(host.Whisparr.Requests, sent => sent.Address.Host == "stashdb.org");
    }

    private static async Task<WhisparrSyncHost> StartAsync(bool fromThePornDb = false, TimeProvider? clock = null)
    {
        var host = await WhisparrSyncHost.StartAsync(clock: clock);
        if (fromThePornDb)
        {
            host.TakeScenesFromThePornDb();
        }

        await host.Library.StudioAsync(
            ExampleLibrary.Studio, fromThePornDb ? "theporndb.net/graphql" : LibrarySeed.StashDb);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
        return host;
    }

    private static JsonObject Hold(WhisparrSyncHost host, string id, string date = "2020-01-01")
        => host.Whisparr.Holds(
            host.Whisparr.Knows(id, ExampleLibrary.Studio, title: "Scene " + id, date: date));

    private static bool AsksTheQueue(SentRequest sent) => sent.Is(HttpMethod.Get, "queue/details");

    private static IEnumerable<string> PicturesAskedFor(WhisparrSyncHost host)
        => host.Whisparr.Requests.Select(sent => sent.Route)
            .Where(route => route.StartsWith("/scenes/", StringComparison.Ordinal));
}
