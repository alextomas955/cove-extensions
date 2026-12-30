using Microsoft.EntityFrameworkCore;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Scene;

public sealed class MovieDetailRouteTests
{
    private const string PageInWhisparr = "http://whisparr:6969/movie/";

    // Whisparr reads a number at the end of its page address as the id of an entry, so the address is made
    // from what Whisparr names the page and never from the id of the movie.
    [Theory]
    [InlineData(4711, null, true, "tmdb:4711")]
    [InlineData(4711, null, false, "tmdb:4711")]
    [InlineData(null, "PK7", true, "tpdbid:PK7")]
    public async Task AMovieIsSaidToBeOneWithItsStateItsQualityAndItsPageInWhisparr(
        int? tmdbId, string? tpdbId, bool monitored, string page)
    {
        await using var host = await StartAsync();
        var video = await host.TakeMovieAsync(host.Whisparr.HoldsMovie(tmdbId, tpdbId, monitored));

        var view = await ReadAsync(host, video);

        Assert.Equivalent(
            Movie(RefusalKind.None, monitored ? WhisparrEntityState.Monitored : WhisparrEntityState.Unmonitored) with
            {
                QualityName = "WEBDL-1080p",
                WhisparrUrl = view.WhisparrUrl,
            },
            view,
            strict: true);
        Assert.Equal(PageInWhisparr + page, Uri.UnescapeDataString(view.WhisparrUrl!));
    }

    [Fact]
    public async Task AMovieWithoutAFileInWhisparrHasNoQuality()
    {
        await using var host = await StartAsync();
        var video = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        host.Whisparr.LosesFile("4711");

        Assert.Null((await ReadAsync(host, video)).QualityName);
    }

    // The entry of another movie has its id after Whisparr was installed again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMovieThatWhisparrNoLongerHasIsStillAMovie(bool anotherHasItsEntry)
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        if (anotherHasItsEntry)
        {
            WhisparrDouble.NamesMovie(movie, 815, null);
        }
        else
        {
            host.Whisparr.Scenes.Clear();
        }

        Assert.Equivalent(Movie(RefusalKind.None, WhisparrEntityState.NotAdded), await ReadAsync(host, video), strict: true);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhereWhisparrDoesNotSayTheVideoIsStillAMovie(bool isOff)
    {
        await using var host = await StartAsync();
        var video = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        host.Whisparr.Unreachable = isOff;
        if (!isOff)
        {
            host.Whisparr.Answering = sent => sent.Route == "movie/list" ? WhisparrDouble.Error() : null;
        }

        Assert.Equivalent(
            Movie(RefusalKind.DidNotReachWhisparr, WhisparrEntityState.StatusUnknown), await ReadAsync(host, video), strict: true);
    }

    [Fact]
    public async Task WithNoConnectionTheVideoIsStillAMovie()
    {
        await using var host = await StartAsync();
        var video = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        await using (var db = host.NewContext())
        {
            await db.Set<WhisparrCredentialEntity>().ExecuteDeleteAsync(Ct);
        }

        Assert.Equivalent(
            Movie(RefusalKind.NotConfigured, WhisparrEntityState.StatusUnknown), await ReadAsync(host, video), strict: true);
    }

    // The user can give the video the id of a scene in Cove. The scene is not the file that Whisparr
    // downloaded, so nothing is changed in Whisparr from here.
    [Fact]
    public async Task AMovieThatWasGivenTheIdOfASceneStaysAMovieAndTakesNoActionOfAScene()
    {
        await using var host = await StartAsync();
        var video = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        await host.GiveSceneIdAsync(video);
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene));
        host.Whisparr.Forget();

        Assert.Equal(VideoItemType.Movie, (await ReadAsync(host, video)).ItemType);
        await host.PostAsync<JobEnqueued>(
            "scenes/batch", new { entityType = "video", verb = "unmonitor", coveIds = new[] { video } });

        Assert.Equal("Nothing was unmonitored. 1 skipped (movie).", (await host.RunJobsAsync()).Summaries[^1]);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task ASceneIsSaidToBeAScene()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);

        Assert.Equal(VideoItemType.Scene, (await ReadAsync(host, 1)).ItemType);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<WhisparrSyncHost> StartAsync() => WhisparrSyncHost.StartSetUpAsync();

    private static SceneDetailView Movie(RefusalKind refusal, WhisparrEntityState state)
        => new(
            refusal, state, null, null, null, ProfileReadDidNotComplete: false, Source: null,
            CoveFileNotInWhisparr: false, Downloads: [])
        {
            ItemType = VideoItemType.Movie,
        };

    private static Task<SceneDetailView> ReadAsync(WhisparrSyncHost host, int video)
        => host.GetAsync<SceneDetailView>($"scene/{video}");
}
