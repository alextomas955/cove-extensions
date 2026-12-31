using System.Text.Json.Nodes;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Deleting;
using WhisparrSync.Setup;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.ChangedIds;

public sealed class MovedMoviesTests
{
    private const string OutOfReach =
        "0 files linked. 1 movie unmonitored because Whisparr cannot use its file where it is now.";

    [Theory]
    [InlineData("/film/The Paper Kite.mp4")]
    [InlineData("/elsewhere/kite.mp4")]
    [InlineData("/elsewhere/The Paper Kite.mp4")]
    public async Task WhisparrUsesTheFileOfAMovieWhereItIsNow(string to)
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();

        await host.MoveInCoveAsync(video, host.LibraryFolder + to);

        Assert.Equal("1 file linked.", await RunAsync(host));
        Assert.Equal([WhisparrDouble.RootFolder + to], FilesOf(host, movie));
        Assert.True(IsMonitored(movie));
        Assert.True(File.Exists(host.LibraryFolder + to));

        host.Whisparr.Forget();
        await ReportAsync(host, video);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();
        Assert.Empty(host.Whisparr.Writes);
    }

    // The movie has this folder already, whatever else is in it.
    [Fact]
    public async Task AMovieThatIsRenamedInItsOwnFolderIsFollowedBesideAnotherVideo()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        var folder = movie["path"]!.GetValue<string>()[WhisparrDouble.RootFolder.Length..];
        await host.AddFileAsync(host.LibraryFolder + folder + "/extras/scene.mp4", await host.Library.SceneAsync());

        await host.MoveInCoveAsync(video, host.LibraryFolder + folder + "/The Paper Kite.mp4");

        Assert.Equal("1 file linked.", await RunAsync(host));
        Assert.Equal([$"{WhisparrDouble.RootFolder}{folder}/The Paper Kite.mp4"], FilesOf(host, movie));
        Assert.True(IsMonitored(movie));
    }

    // Whisparr had read the folder before Cove told it, and has no file for the movie any more.
    [Fact]
    public async Task AMovieWhoseFileWhisparrLostGetsItBack()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        host.Whisparr.LosesFile("4711");

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/kite.mp4");

        Assert.Equal("1 file linked.", await RunAsync(host));
        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/kite.mp4"], FilesOf(host, movie));
    }

    // Whisparr would take the other video for the movie, and delete it with the folder of the movie.
    [Theory]
    [InlineData("/shared/another.mp4")]
    [InlineData("/shared/below/another.mp4")]
    public async Task AMovieNeverGetsAFolderWithAnotherVideo(string other)
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        await host.AddFileAsync(host.LibraryFolder + other, await host.Library.SceneAsync());
        var before = movie["path"]!.GetValue<string>();

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/shared/kite.mp4");

        Assert.Equal(OutOfReach, await RunAsync(host));
        Assert.Equal(before, movie["path"]!.GetValue<string>());
        Assert.False(IsMonitored(movie));

        host.Whisparr.Forget();
        await ReportAsync(host, video);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task AMovieIsUnmonitoredWhenWhisparrRefusesTheFolder()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        host.Whisparr.Holds(host.Whisparr.Knows("a"))["path"] = WhisparrDouble.RootFolder + "/shared";

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/shared/kite.mp4");

        Assert.Equal(OutOfReach, await RunAsync(host));
        Assert.False(IsMonitored(movie));
    }

    [Fact]
    public async Task AMovieIsUnmonitoredWhenItsFileMovesToWhereWhisparrCannotUseIt()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        host.Whisparr.HoldsRootFolder("/config/second");
        var unseen = host.AddLibraryFolder("/config/second");
        host.Whisparr.RootFolders.RemoveAt(1);

        await host.MoveInCoveAsync(video, unseen + "/film/kite.mp4");

        Assert.EndsWith(
            "1 movie unmonitored because Whisparr cannot use its file where it is now.",
            await RunAsync(host),
            StringComparison.Ordinal);
        Assert.False(IsMonitored(movie));
    }

    // Whisparr states the size of all parts together, so nothing says which one is which.
    [Fact]
    public async Task AMovieInSeveralFilesIsLeftAlone()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/kite.mp4");
        await host.AddFileAsync(host.LibraryFolder + "/elsewhere/kite part 2.mp4", video);
        movie["sizeOnDisk"] = 987_654;
        host.Whisparr.Forget();

        Assert.Equal("No file had to change.", await RunAsync(host));
        Assert.Empty(host.Whisparr.Writes);
        Assert.True(IsMonitored(movie));
    }

    // The movie can be gone from the video, and only the file of a merged scene left.
    [Fact]
    public async Task TheOnlyFileIsNotGivenWhileWhisparrHasAnotherOne()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        movie["sizeOnDisk"] = 987_654;
        host.Whisparr.Forget();

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/kite.mp4");

        Assert.Equal("No file had to change.", await RunAsync(host));
        Assert.Empty(host.Whisparr.Writes);
    }

    // While the drive is away, nothing says that Whisparr cannot use the file.
    [Fact]
    public async Task AMovieStaysMonitoredWhileItsDriveIsAway()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        var to = host.LibraryFolder + "/elsewhere/kite.mp4";
        await host.MoveInCoveAsync(video, to);
        File.Move(to, to + "-away");

        Assert.Equal("Some files were not linked: they are not on disk.", await RunAsync(host));
        Assert.True(IsMonitored(movie));

        File.Move(to + "-away", to);
        await host.EndLibraryScanAsync();
        await RunAsync(host);
        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/kite.mp4"], FilesOf(host, movie));
        Assert.True(IsMonitored(movie));
    }

    [Theory]
    [InlineData("the library path", "Nothing under ")]
    [InlineData("the movie", "0 files linked, 1 movie not confirmed by Whisparr.")]
    public async Task AMovieStaysMonitoredWhileWhisparrDoesNotAnswerAbout(string what, string said)
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        const string Second = WhisparrDouble.RootFolder + "/second";
        var second = host.AddLibraryFolder(Second);
        var stored = await host.StoredOptionsAsync();
        await host.StoreOptionsAsync(stored with
        {
            InstanceSettings = stored.InstanceSettings with
            {
                OutboundMappings = [new() { CoveRoot = second, InstanceRoot = Second }],
            },
        });
        host.Whisparr.Answering = sent => IsAboutIt(sent) ? WhisparrDouble.Error() : null;

        await host.MoveInCoveAsync(video, second + "/film/kite.mp4");

        Assert.StartsWith(said, await RunAsync(host), StringComparison.Ordinal);
        Assert.True(IsMonitored(movie));
        Assert.True(await IsStillToTellAsync(host));

        bool IsAboutIt(SentRequest sent)
            => what == "the movie"
                ? sent.Method == HttpMethod.Put
                : sent.Query("path")?.StartsWith(Second, StringComparison.Ordinal) is true;
    }

    [Fact]
    public async Task NothingIsSentForAMovieThatWhisparrDoesNotHaveAnyMore()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        host.Whisparr.Scenes.Remove(movie);
        host.Whisparr.Forget();

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/kite.mp4");

        Assert.Equal("No file had to change.", await RunAsync(host));
        Assert.Empty(host.Whisparr.Writes);
        Assert.False(await IsStillToTellAsync(host));
    }

    [Fact]
    public async Task AMoveIsNotFinishedWhileWhisparrDoesNotAnswerForTheMovie()
    {
        await using var host = await StartAsync(new MovableClock(DateTimeOffset.UtcNow));
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await RunningWorker.RunOnePassAsync(host);
        await host.RunJobsAsync();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "movie/list") ? WhisparrDouble.Error() : null;

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/kite.mp4");

        Assert.Equal("0 files linked, 1 movie not confirmed by Whisparr.", await RunAsync(host));
        Assert.True(await IsStillToTellAsync(host));

        host.Whisparr.Answering = null;
        host.Clock.Advance(SetupReadingHold.Lifetime);
        await RunningWorker.RunOnePassAsync(host);
        await host.RunJobsAsync();
        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/kite.mp4"], FilesOf(host, movie));
        Assert.False(await IsStillToTellAsync(host));
    }

    [Fact]
    public async Task ALibrarySyncTellsWhisparrOfAMovedMovieToo()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        host.Whisparr.Unreachable = true;
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/kite.mp4");
        await host.RunJobsAsync();
        host.Whisparr.Unreachable = false;
        await host.HoldSetupAsync();

        await host.SyncLibraryAsync();

        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/kite.mp4"], FilesOf(host, movie));
        Assert.False(await IsStillToTellAsync(host));
    }

    // The scene has a file of its own, and the video goes on being the movie.
    [Fact]
    public async Task TheFileOfAMergedSceneIsNotGivenToTheMovie()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/kite.mp4");
        await host.AddFileAsync(host.LibraryFolder + "/other/scene.mp4", video);

        await RunAsync(host);

        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/kite.mp4"], FilesOf(host, movie));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<WhisparrSyncHost> StartAsync(TimeProvider? clock = null)
    {
        var host = await WhisparrSyncHost.StartSetUpAsync(clock ?? new WaitingClock());
        await host.HoldSetupAsync();
        return host;
    }

    private static Task ReportAsync(WhisparrSyncHost host, int video)
        => host.Extension.OnEventAsync(new ExtensionEvent("video.updated", "video", video), Ct);

    private static async Task<string> RunAsync(WhisparrSyncHost host)
        => (await host.RunJobsAsync()).Summaries[^1];

    private static bool IsMonitored(JsonObject movie) => movie["monitored"]!.GetValue<bool>();

    private static string[] FilesOf(WhisparrSyncHost host, JsonObject movie)
        => [.. host.Whisparr.SceneFiles
            .Where(file => file["movieId"]!.GetValue<int>() == movie["id"]!.GetValue<int>())
            .Select(file => file["path"]!.GetValue<string>())];

    private static async Task<bool> IsStillToTellAsync(WhisparrSyncHost host)
    {
        await using var db = host.NewContext();
        return await db.Set<DownloadedFileEntity>().AnyAsync(row => row.ToTell, Ct);
    }
}
