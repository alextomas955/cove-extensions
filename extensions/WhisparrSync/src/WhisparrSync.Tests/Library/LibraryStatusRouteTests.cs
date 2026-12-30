using System.Net;
using System.Net.Http.Json;
using Cove.Core.Entities;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Library;

public sealed class LibraryStatusRouteTests
{
    private const string First = "023bacff-8d1d-4f27-bac5-bdaf833f5616";
    private const string Second = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";
    private const string Third = "7b1e4d90-2c3a-4f81-95d6-0a8b7c6e5f43";
    private const string Fourth = "9d2f5ea1-3d4b-4092-a6e7-1b9c8d7f6054";

    private const string StashDbInFull = "https://stashdb.org/graphql";

    // An identifier below one names nothing in Cove, and an empty list asks nothing.
    [Theory]
    [InlineData("studio")]
    [InlineData("studio", 0)]
    [InlineData("studio", -1)]
    [InlineData("7", 1)]
    [InlineData("studios", 1)]
    public async Task ARequestThisRouteCannotReadIsRefusedAndWhisparrIsNotAsked(string kind, params int[] coveIds)
    {
        await using var host = await WhisparrSyncHost.StartAsync();

        using var answered = await SendAsync(host, kind, coveIds);

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Whisparr.Requests);
    }

    [Fact]
    public async Task ALongerListIsAnsweredForItsFirstFortyAndSaysThereAreMore()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        int[] page = [.. Enumerable.Range(1, 40)];

        var whole = await ReadAsync(host, "studio", page);
        var longer = await ReadAsync(host, "studio", [.. page, 41]);

        Assert.False(whole.MoreNotAnswered);
        Assert.Equal(page, whole.Rows.Select(row => row.CoveId));
        Assert.True(longer.MoreNotAnswered);
        Assert.Equal(page, longer.Rows.Select(row => row.CoveId));
    }

    // One request for the page however many cards it has, in Cove's own order, and none to a metadata
    // provider: the library names each card already.
    [Theory]
    [InlineData("studio", LibraryCardKind.Studio)]
    [InlineData("performer", LibraryCardKind.Performer)]
    public async Task APageOfStudiosOrPerformersIsOneRequest(string kind, LibraryCardKind answeredAs)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var monitored = await host.Library.AddAsync(kind, First);
        var unmonitored = await host.Library.AddAsync(kind, Second);
        var absent = await host.Library.AddAsync(kind, Third);
        var unnamed = await host.Library.AddAsync(kind, null);
        host.Whisparr.Holds(kind, First, monitored: true);
        host.Whisparr.Holds(kind, Second, monitored: false);
        host.Whisparr.Holds(kind, Fourth, monitored: true);

        var view = await ReadAsync(host, kind, unnamed, absent, unmonitored, monitored);

        Assert.Equal(answeredAs, view.Kind);
        Assert.Equal(MetadataSource.StashDb, view.Source);
        Assert.Equal(LibraryStatusRefusalKind.None, view.Refusal);
        Assert.Equal(
            [
                new LibraryStatusRow(unnamed, null),
                new LibraryStatusRow(absent, new LibraryCardReading(WhisparrEntityState.NotAdded)),
                new LibraryStatusRow(unmonitored, new LibraryCardReading(WhisparrEntityState.Unmonitored)),
                new LibraryStatusRow(monitored, new LibraryCardReading(WhisparrEntityState.Monitored)),
            ],
            view.Rows);
        Assert.Equal([$"POST {kind}/list"], CardRequests(host));
        Assert.Equal([Third, Second, First], AskedFor(host, kind + "/list"));
        Assert.Empty(Log(host));
    }

    // Forty cards are the most that one request can name.
    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    [InlineData("video")]
    public async Task TheLibraryIsAskedOnceForTheIdsOfAPageOfCards(string kind)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var page = new List<int>();
        for (var card = 0; card < 40; card++)
        {
            page.Add(await host.Library.AddAsync(kind, $"card-{card}"));
        }

        using var queries = new WatchedQueries(host, $"\"{kind}_remote_ids\"");

        var view = await ReadAsync(host, kind, [.. page]);

        Assert.Equal(40, view.Rows.Count(row => row.Reading is not null));
        Assert.Single(queries.Asked);
    }

    [Fact]
    public async Task APageOfScenesIsOneRequestAndOneReadOfTheExclusions()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var withFile = await host.Library.SceneAsync(First);
        var withoutFile = await host.Library.SceneAsync(Second);
        var absent = await host.Library.SceneAsync(Third);
        var excluded = await host.Library.SceneAsync(Fourth);
        var held = host.Whisparr.Holds(host.Whisparr.Knows(First), monitored: true);
        host.Whisparr.HoldsFile(held, "/config/library/scene.mp4", 1);
        host.Whisparr.Holds(host.Whisparr.Knows(Second), monitored: false);
        host.Whisparr.Excludes(Fourth);

        var view = await ReadAsync(host, "video", excluded, absent, withoutFile, withFile);

        Assert.Equal(LibraryCardKind.Video, view.Kind);
        Assert.Equal(
            [
                new LibraryStatusRow(excluded, new LibraryCardReading(WhisparrEntityState.Excluded, false)),
                new LibraryStatusRow(absent, new LibraryCardReading(WhisparrEntityState.NotAdded, false)),
                new LibraryStatusRow(withoutFile, new LibraryCardReading(WhisparrEntityState.Unmonitored, false)),
                new LibraryStatusRow(withFile, new LibraryCardReading(WhisparrEntityState.Monitored, true)),
            ],
            view.Rows);
        Assert.Equal(["GET exclusions", "POST movie/list"], CardRequests(host));
    }

    // The video of a movie has no id in Cove, and a card without an answer says that the id is missing.
    [Fact]
    public async Task ACardOfAMovieIsAnsweredLikeOneOfASceneAndAllMoviesInOneRequest()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var movie = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        var second = host.Whisparr.HoldsMovie(815, monitored: false);
        var withoutFile = await host.TakeMovieAsync(second, "/film/second.mp4");
        host.Whisparr.LosesFile("815");
        var gone = await host.TakeMovieAsync(host.Whisparr.HoldsMovie(null, "PK7"), "/film/third.mp4");
        host.Whisparr.Scenes.RemoveAt(2);
        host.Whisparr.Forget();

        var view = await ReadAsync(host, "video", movie, withoutFile, gone);

        Assert.Equal(
            [
                new LibraryStatusRow(movie, new LibraryCardReading(WhisparrEntityState.Monitored, true)),
                new LibraryStatusRow(withoutFile, new LibraryCardReading(WhisparrEntityState.Unmonitored, false)),
                new LibraryStatusRow(gone, new LibraryCardReading(WhisparrEntityState.NotAdded, false)),
            ],
            view.Rows);
        Assert.Single(host.Whisparr.Requests, sent => sent.Route == "movie/list");

        host.Whisparr.Answering = sent => sent.Route == "movie/list" ? WhisparrDouble.Error() : null;
        view = await ReadAsync(host, "video", movie);
        Assert.Equal(
            (new LibraryCardReading(WhisparrEntityState.StatusUnknown), LibraryStatusRefusalKind.InstanceUnreachable),
            (Assert.Single(view.Rows).Reading, view.Refusal));
    }

    // A scene with two ids of one source names two scenes, and which of them is meant is not known. An
    // id of another source says nothing either way.
    [Fact]
    public async Task ASceneIsAskedAboutByTheOneIdItHasInTheSourceOfWhisparr()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var spelledInFull = await host.Library.SceneAsync(First, endpoint: StashDbInFull);
        var sameIdTwice = await host.Library.SceneAsync(Second);
        await AddIdentifierAsync(host, sameIdTwice, StashDbInFull, Second);
        var alsoInTheOtherSource = await host.Library.SceneAsync(Third);
        await AddIdentifierAsync(host, alsoInTheOtherSource, IdentityEndpoint.ThePornDb, Fourth);
        var onlyInTheOtherSource = await host.Library.SceneAsync(Fourth, endpoint: IdentityEndpoint.ThePornDb);
        var twoIds = await host.Library.SceneAsync(First);
        await AddIdentifierAsync(host, twoIds, StashDbInFull, Second);
        var unnamed = await host.Library.SceneAsync();
        int[] page = [twoIds, unnamed, onlyInTheOtherSource, alsoInTheOtherSource, sameIdTwice, spelledInFull];

        var view = await ReadAsync(host, "video", page);

        Assert.Equal(page, view.Rows.Select(row => row.CoveId));
        Assert.Equal(
            [alsoInTheOtherSource, sameIdTwice, spelledInFull],
            view.Rows.Where(row => row.Reading is not null).Select(row => row.CoveId));
        Assert.Equal([Third, Second, First], AskedFor(host, "movie/list"));
    }

    // The scene's own tab says which of the two it is, because a user puts them right in two ways.
    [Theory]
    [InlineData(null, RefusalKind.NoIdentityInThisNamespace)]
    [InlineData(Second, RefusalKind.SeveralIdentitiesInThisNamespace)]
    public async Task ASceneThatIsNotAskedAboutSaysWhyOnItsOwnTab(string? secondId, RefusalKind expected)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var scene = await host.Library.SceneAsync(secondId is null ? null : First);
        if (secondId is not null)
        {
            await AddIdentifierAsync(host, scene, StashDbInFull, secondId);
        }

        var view = await host.GetAsync<SceneDetailView>("scene/" + scene);

        Assert.Equal(expected, view.Refusal);
    }

    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    [InlineData("video")]
    public async Task APageOfCardsWithNoIdAsksWhisparrForNone(string kind)
    {
        await using var host = await WhisparrSyncHost.StartAsync();

        var view = await ReadAsync(host, kind, await host.Library.AddAsync(kind, null));

        Assert.Null(Assert.Single(view.Rows).Reading);
        Assert.Equal(LibraryStatusRefusalKind.None, view.Refusal);
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Route.EndsWith("/list", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NoSavedConnectionIsSaidOnceForThePage()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);

        var view = await ReadAsync(host, "studio", await host.Library.AddAsync("studio", First));

        Assert.Empty(view.Rows);
        Assert.Equal(LibraryStatusRefusalKind.NoInstanceConnected, view.Refusal);
    }

    // Each reason sends the user to another place: the key, Whisparr's own log, or Whisparr itself.
    // An answer that is no list is not read as one that names nothing, which would say "not added".
    [Theory]
    [InlineData("studio", 401, LibraryStatusRefusalKind.KeyRejected)]
    [InlineData("video", 403, LibraryStatusRefusalKind.KeyRejected)]
    [InlineData("studio", 400, LibraryStatusRefusalKind.InstanceRefused)]
    [InlineData("video", 400, LibraryStatusRefusalKind.InstanceRefused)]
    [InlineData("studio", 500, LibraryStatusRefusalKind.InstanceUnreachable)]
    [InlineData("video", 500, LibraryStatusRefusalKind.InstanceUnreachable)]
    [InlineData("studio", 200, LibraryStatusRefusalKind.InstanceRefused)]
    [InlineData("video", 200, LibraryStatusRefusalKind.InstanceRefused)]
    public async Task ARequestThatGaveNoListMarksNoCardAndSaysWhy(
        string kind, int status, LibraryStatusRefusalKind expected)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var card = await host.Library.AddAsync(kind, First);
        host.Whisparr.Answering = sent => IsCards(sent)
            ? WhisparrDouble.Json((HttpStatusCode)status, """{"message":"not a list"}""")
            : null;

        var view = await ReadAsync(host, kind, card);

        Assert.Equal(
            new LibraryCardReading(WhisparrEntityState.StatusUnknown), Assert.Single(view.Rows).Reading);
        Assert.Equal(expected, view.Refusal);
    }

    // Whisparr takes the connection and then stops, or gives no answer at all. No card is asked about by
    // itself after that, and one line in the log says which address failed and how.
    [Theory]
    [InlineData("studio", true)]
    [InlineData("studio", false)]
    [InlineData("video", true)]
    [InlineData("video", false)]
    public async Task ARequestWhisparrDidNotAnswerMarksNoCardAndLeavesOneLine(
        string kind, bool timedOut)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var first = await host.Library.AddAsync(kind, First);
        var second = await host.Library.AddAsync(kind, Second);
        host.Whisparr.Answering = sent => (IsCards(sent), timedOut) switch
        {
            (false, _) => null,
            (_, true) => throw new TaskCanceledException("The request timed out."),
            _ => WhisparrDouble.CutShort(),
        };

        var view = await ReadAsync(host, kind, first, second);

        Assert.Equal(LibraryStatusRefusalKind.InstanceUnreachable, view.Refusal);
        Assert.Equal(2, view.Rows.Count);
        Assert.All(view.Rows, row => Assert.Equal(WhisparrEntityState.StatusUnknown, row.Reading!.State));
        Assert.All(
            host.Whisparr.Requests.Where(IsCards), sent => Assert.Equal(2, sent.Json!.AsArray().Count));
        Assert.EndsWith(
            timedOut
                ? "Whisparr at whisparr gave no usable answer about a scene, studio or performer (TaskCanceledException)"
                : "Whisparr at whisparr gave no usable answer about a scene, studio or performer "
                    + "(HttpRequestException caused by IOException)",
            Assert.Single(Log(host)),
            StringComparison.Ordinal);
    }

    // A user who left the page, or a Cove that stops, says nothing about Whisparr.
    [Theory]
    [InlineData("studio")]
    [InlineData("video")]
    public async Task ARequestTheReaderGaveUpOnEndsAndIsNotReportedAsWhisparrsFailure(string kind)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var card = await host.Library.AddAsync(kind, First);
        using var left = new CancellationTokenSource();
        host.Whisparr.Arriving = async sent =>
        {
            if (IsCards(sent))
            {
                await left.CancelAsync();
                left.Token.ThrowIfCancellationRequested();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.RunRouteAsync(
            "library/{kind}/status", new { kind }, new { coveIds = new[] { card } }, left.Token));

        Assert.Empty(Log(host));
    }

    [Theory]
    [InlineData(401, LibraryStatusRefusalKind.KeyRejected)]
    [InlineData(400, LibraryStatusRefusalKind.InstanceRefused)]
    [InlineData(500, LibraryStatusRefusalKind.InstanceUnreachable)]
    public async Task WhereTheSourceOfWhisparrIsNotKnownNoCardIsAskedAbout(
        int status, LibraryStatusRefusalKind expected)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var studio = await host.Library.AddAsync("studio", First);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "config/metadatasource")
            ? WhisparrDouble.Json((HttpStatusCode)status, "")
            : null;

        var view = await ReadAsync(host, "studio", studio);

        Assert.Empty(view.Rows);
        Assert.Equal(expected, view.Refusal);
        Assert.DoesNotContain(host.Whisparr.Requests, IsCards);
    }

    // Without the exclusions no card can say that its scene is not excluded. The list of scenes still
    // says which of them have a file. An answer to either request shows that Whisparr runs, so a refusal
    // is said before a request that had no answer.
    [Theory]
    [InlineData(401, 200, LibraryStatusRefusalKind.KeyRejected)]
    [InlineData(401, 0, LibraryStatusRefusalKind.KeyRejected)]
    [InlineData(0, 401, LibraryStatusRefusalKind.KeyRejected)]
    [InlineData(200, 200, LibraryStatusRefusalKind.InstanceRefused)]
    [InlineData(0, 200, LibraryStatusRefusalKind.InstanceUnreachable)]
    public async Task WhereTheExclusionsWereNotReadNoSceneIsMarked(
        int exclusions, int scenes, LibraryStatusRefusalKind expected)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var scene = await host.Library.SceneAsync(First);
        host.Whisparr.Answering = sent => sent.Route switch
        {
            "exclusions" => AnswerOf(exclusions, "<!doctype html><html></html>"),
            "movie/list" => AnswerOf(scenes, "[]"),
            _ => null,
        };

        var view = await ReadAsync(host, "video", scene);

        Assert.Equal(expected, view.Refusal);
        Assert.Equal(
            new LibraryCardReading(WhisparrEntityState.StatusUnknown, scenes == 200 ? false : null),
            Assert.Single(view.Rows).Reading);

        static HttpResponseMessage AnswerOf(int status, string body)
            => status == 0 ? WhisparrDouble.CutShort() : WhisparrDouble.Json((HttpStatusCode)status, body);
    }

    [Fact]
    public async Task AnExcludedSceneSaysSoWhereTheListOfScenesWasNotRead()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var excluded = await host.Library.SceneAsync(First);
        var other = await host.Library.SceneAsync(Second);
        host.Whisparr.Excludes(First);
        host.Whisparr.Answering = sent => IsCards(sent) ? WhisparrDouble.CutShort() : null;

        var view = await ReadAsync(host, "video", excluded, other);

        Assert.Equal(
            [WhisparrEntityState.Excluded, WhisparrEntityState.StatusUnknown],
            view.Rows.Select(row => row.Reading!.State));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<HttpResponseMessage> SendAsync(WhisparrSyncHost host, string kind, int[] coveIds)
        => host.Http.PostAsJsonAsync(host.Route($"library/{kind}/status"), new { coveIds }, Ct);

    private static async Task<LibraryStatusView> ReadAsync(
        WhisparrSyncHost host, string kind, params int[] coveIds)
        => await host.PostAsync<LibraryStatusView>($"library/{kind}/status", new { coveIds });

    private static async Task AddIdentifierAsync(
        WhisparrSyncHost host, int videoId, string endpoint, string remoteId)
    {
        await using var db = host.NewContext();
        db.Add(new VideoRemoteId { VideoId = videoId, Endpoint = endpoint, RemoteId = remoteId });
        await db.SaveChangesAsync(Ct);
    }

    private static bool IsCards(SentRequest sent) => sent.Route.EndsWith("/list", StringComparison.Ordinal);

    // Leaves out what the connection itself asks, which is held between two pages.
    private static List<string> CardRequests(WhisparrSyncHost host)
        => [.. host.Whisparr.Requests
            .Select(sent => sent.ToString())
            .Where(sent => sent is not ("GET config/metadatasource" or "GET system/status"))];

    private static List<string> AskedFor(WhisparrSyncHost host, string route)
        => [.. Assert.Single(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Post, route))
            .Json!.AsArray().Select(id => id!.GetValue<string>())];

    private static List<string> Log(WhisparrSyncHost host) => [.. host.Log.Lines.Select(line => line.Message)];
}
