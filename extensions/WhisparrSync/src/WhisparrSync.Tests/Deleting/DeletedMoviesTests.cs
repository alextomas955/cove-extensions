using System.Text.Json.Nodes;
using Cove.Core.Entities;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Deleting;

// The videos of movies have no id in Cove, so what Whisparr downloaded is known from this extension's own
// tables alone.
public sealed class DeletedMoviesTests
{
    private const string Arrives = "/film/kite.mp4";

    private const string SceneArrives = "/arrived/scene.mp4";

    private const string Unmonitored = "1 movie unmonitored because you deleted its file.";

    private const string NothingFound = "No link to a deleted file was found.";

    [Theory]
    [InlineData(DeletedFileBehavior.Unmonitor, false, 0, Unmonitored)]
    [InlineData(DeletedFileBehavior.Exclude, false, 1, "1 movie excluded because you deleted its file.")]
    [InlineData(DeletedFileBehavior.KeepMonitored, true, 0, NothingFound)]
    public async Task WhisparrIsToldOfADeletedMovieAsTheSettingSaysAndOnce(
        DeletedFileBehavior behavior, bool monitored, int excluded, string said)
    {
        await using var host = await StartAsync(behavior);
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);

        await DeleteAsync(host, video);

        Assert.Equal(said, await RunAsync(host));
        Assert.Equal(monitored, IsMonitored(movie));
        Assert.Equal(excluded, host.Whisparr.Exclusions.Count);
        Assert.All(host.Whisparr.Exclusions, row => Assert.Equal(
            ("4711", "movie"), (row["foreignId"]!.GetValue<string>(), row["type"]!.GetValue<string>())));
        await AssertNothingIsRememberedAsync(host);
    }

    // Each scene and each movie is looked up in its own way, and the job counts both.
    [Fact]
    public async Task ASceneAndAMovieDeletedTogetherAreHandledByOneJob()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var film = await host.TakeMovieAsync(movie);
        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + "/arrived/scene.mp4", DateTimeOffset.UtcNow));
        var scene = (await host.ArrivedAsync()).VideoId!.Value;
        await DeleteAsync(host, film);
        await DeleteAsync(host, scene, "/arrived/scene.mp4");

        var ran = await host.RunJobsAsync();

        Assert.Equal("1 scene and 1 movie unmonitored because you deleted their files.", ran.Summaries[^1]);
        Assert.Equal(
            ["Deleted scene 1 of 2", "Deleted movie 2 of 2"],
            ran.Reports.Select(report => report.SubTask));
        Assert.False(IsMonitored(movie));
        Assert.False(IsMonitored(host.Whisparr.SceneRow("a")));
    }

    // Cove reports a save for each rename and each edit.
    [Fact]
    public async Task AMovieThatWasRenamedAndSavedIsStillAMovieWhenItIsDeleted()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        const string Renamed = "/film/The Paper Kite.mp4";
        File.Move(host.LibraryFolder + Arrives, host.LibraryFolder + Renamed);
        host.Whisparr.LosesFile("4711");
        await host.Library.ChangeAsync<VideoFile>(
            (await host.Library.FileAtAsync(host.LibraryFolder + Arrives))!.Value,
            file => file.Basename = "The Paper Kite.mp4");
        await ReportAsync(host, "updated", video);

        await DeleteAsync(host, video, Renamed);

        Assert.Equal(Unmonitored, await RunAsync(host));
        Assert.False(IsMonitored(movie));
    }

    // Renamer names a file from its title. A video that gets another title leaves its name to the next file.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AVideoThatHasTheEarlierNameOfADeletedMovieIsNotTheMovie(bool savedBeforeTheJob)
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var film = await host.TakeMovieAsync(movie);
        const string Renamed = "/film/The Paper Kite.mp4";
        File.Move(host.LibraryFolder + Arrives, host.LibraryFolder + Renamed);
        host.Whisparr.LosesFile("4711");
        await host.Library.ChangeAsync<VideoFile>(
            (await host.Library.FileAtAsync(host.LibraryFolder + Arrives))!.Value,
            file => file.Basename = "The Paper Kite.mp4");
        await ReportAsync(host, "updated", film);
        var scene = await TakeSceneAsync(host, Arrives);

        await DeleteAsync(host, film, Renamed);
        if (savedBeforeTheJob)
        {
            await ReportAsync(host, "updated", scene);
        }

        Assert.Equal(Unmonitored, await RunAsync(host));
        Assert.False(IsMonitored(movie));
        await using var db = host.NewContext();
        Assert.Equal(["a"], await db.Set<DownloadedFileEntity>().Select(row => row.RemoteId).Distinct().ToListAsync(Ct));
        Assert.Empty(await db.Set<DownloadedMovieEntity>().ToListAsync(Ct));
    }

    // Whisparr does not have the movie under the id Cove knows, which reads the same as one that the user
    // removed there.
    [Theory]
    [InlineData(4711)]
    [InlineData(null)]
    public async Task AMovieThatWhisparrGaveAnotherIdIsStillFound(int? tmdbId)
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie(4711, tmdbId is null ? "PK7" : null);
        var video = await host.TakeMovieAsync(movie);
        WhisparrDouble.NamesMovie(movie, 4711, tmdbId is null ? "PK8" : "PK7");

        await DeleteAsync(host, video);

        Assert.Equal(Unmonitored, await RunAsync(host));
        Assert.False(IsMonitored(movie));
    }

    [Fact]
    public async Task ADeleteWhileWhisparrIsStoppedIsToldAfterTheNextScan()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        host.Whisparr.Unreachable = true;
        await DeleteAsync(host, video);
        await RunAsync(host);
        Assert.True(IsMonitored(movie));

        host.Whisparr.Unreachable = false;
        await host.EndLibraryScanAsync();

        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    [Fact]
    public async Task AChangeWhisparrDidNotTakeIsSaidAndSentAgain()
    {
        await using var host = await StartAsync();
        var video = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch ? WhisparrDouble.Error() : null;
        await DeleteAsync(host, video);
        Assert.Equal(
            "Whisparr did not change 1 movie whose file you deleted. The next Cove scan or library sync tries again.",
            await RunAsync(host));

        host.Whisparr.Answering = null;
        await host.EndLibraryScanAsync();

        Assert.Equal(Unmonitored, await RunAsync(host));
    }

    [Fact]
    public async Task WhisparrIsToldNothingWhereTheFileStays()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await ForgetAsync(host, video);
        await ReportAsync(host, "deleted", video);

        Assert.Equal(NothingFound, await RunAsync(host));

        Assert.True(IsMonitored(movie));
        await AssertNothingIsRememberedAsync(host);
    }

    // Cove gives the files to the kept video, reports that one as saved, and then the other one as deleted.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AfterAMergeTheKeptVideoIsTheMovie(bool thenDeleted)
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        var kept = await host.Library.SceneAsync();
        await host.Library.ChangeAsync<VideoFile>(
            (await host.Library.FileAtAsync(host.LibraryFolder + Arrives))!.Value, file => file.VideoId = kept);
        await ForgetAsync(host, video);
        host.Whisparr.Unreachable = true;
        await ReportAsync(host, "updated", kept);
        await ReportAsync(host, "deleted", video);

        Assert.Equal(
            VideoItemType.Movie, (await host.GetAsync<SceneDetailView>($"scene/{kept}")).ItemType);

        host.Whisparr.Unreachable = false;
        if (thenDeleted)
        {
            await DeleteAsync(host, kept);
            Assert.EndsWith(Unmonitored, await RunAsync(host), StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(kept, await host.TakeMovieAsync(movie, "/film/larger.mp4"));
        }

        Assert.Equal(!thenDeleted, IsMonitored(movie));
    }

    // Whisparr would otherwise download the scene again.
    [Fact]
    public async Task WhisparrIsToldOfADeletedSceneWhereAMovieHasItsId()
    {
        await using var host = await StartAsync();
        var (_, scene) = await MovieAndSceneAsync(host);

        await DeleteAsync(host, scene, SceneArrives);

        Assert.Equal("1 scene unmonitored because you deleted its file.", await RunAsync(host));
        Assert.False(IsMonitored(host.Whisparr.SceneRow("a")));
    }

    // The history still names the import, and the user kept the file.
    [Fact]
    public async Task ADeletedSceneDoesNotComeBackFromTheHistoryWhereAMovieHasItsId()
    {
        await using var host = await StartAsync(clock: new MovableClock(DateTimeOffset.UtcNow));
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var (_, scene) = await MovieAndSceneAsync(host);
        await ForgetAsync(host, scene);
        await ReportAsync(host, "deleted", scene);

        await worker.PassAsync();

        Assert.DoesNotContain(await host.FilesAsync(), file => file.Path == host.LibraryFolder + SceneArrives);
    }

    // The file of the scene is on the video of the movie then, under any name that Cove gives it.
    [Fact]
    public async Task ASceneMergedIntoAMovieIsToldOfOnceThatVideoIsDeleted()
    {
        await using var host = await StartAsync();
        var (movie, scene) = await MovieAndSceneAsync(host);
        var file = (await host.Library.FileAtAsync(host.LibraryFolder + SceneArrives))!.Value;
        await host.Library.ChangeAsync<VideoFile>(file, row => row.VideoId = movie);
        await ForgetAsync(host, scene);
        await ReportAsync(host, "updated", movie);
        await ReportAsync(host, "deleted", scene);
        const string Renamed = "/arrived/A Kite Day.mp4";
        File.Move(host.LibraryFolder + SceneArrives, host.LibraryFolder + Renamed);
        host.Whisparr.LosesFile("a");
        await host.Library.ChangeAsync<VideoFile>(file, row => row.Basename = "A Kite Day.mp4");
        await ReportAsync(host, "updated", movie);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();
        Assert.True(IsMonitored(host.Whisparr.SceneRow("a")));

        File.Delete(host.LibraryFolder + Renamed);
        await DeleteAsync(host, movie);

        Assert.Equal("1 scene and 1 movie unmonitored because you deleted their files.", await RunAsync(host));
        Assert.False(IsMonitored(host.Whisparr.SceneRow("a")));
    }

    // Renamer gets the event of the kept video first, and has renamed the file before this extension sees the
    // event. Cove handles the event of the deleted video beside it.
    [Theory]
    [InlineData(Seen.BeforeTheRename)]
    [InlineData(Seen.AfterTheRename)]
    [InlineData(Seen.WithTheJobBeforeTheKeptOne)]
    public async Task AMovieMergedIntoASceneKeepsItsFileWhenThatSceneIsDownloadedAgain(Seen deleted)
    {
        await using var host = await StartAsync();
        await host.StoreOptionsAsync(
            await host.StoredOptionsAsync() with { UpgradeBehavior = UpgradeBehavior.Replace });
        var movie = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        var kept = await TakeSceneAsync(host);
        const string Renamed = "/film/A Kite Day.mp4";
        await MergeAsync(host, movie, kept, Arrives, Renamed, deleted);

        await TakeSceneAsync(host, "/arrived/better.mp4");

        Assert.Equal(
            kept, Assert.Single(await host.FilesAsync(), file => file.Path == host.LibraryFolder + Renamed).VideoId);
        Assert.Equal(
            VideoItemType.Movie, (await host.GetAsync<SceneDetailView>($"scene/{kept}")).ItemType);
    }

    [Theory]
    [InlineData(Seen.BeforeTheRename)]
    [InlineData(Seen.AfterTheRename)]
    [InlineData(Seen.WithTheJobBeforeTheKeptOne)]
    public async Task ASceneMergedIntoAMovieAndRenamedIsToldOfOnceThatVideoIsDeleted(Seen deleted)
    {
        await using var host = await StartAsync();
        var (movie, scene) = await MovieAndSceneAsync(host);
        const string Renamed = "/arrived/A Kite Day.mp4";
        await MergeAsync(host, scene, movie, SceneArrives, Renamed, deleted);
        host.Whisparr.LosesFile("a");
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();
        Assert.True(IsMonitored(host.Whisparr.SceneRow("a")));

        File.Delete(host.LibraryFolder + Renamed);
        await DeleteAsync(host, movie);

        Assert.Equal("1 scene and 1 movie unmonitored because you deleted their files.", await RunAsync(host));
        Assert.False(IsMonitored(host.Whisparr.SceneRow("a")));
    }

    // Renamer can move the file to another drive, and the link is then the only name of the old one.
    [Fact]
    public async Task WhisparrIsNotToldOfALinkedSceneWhoseFileIsOnAMovieNow()
    {
        await using var host = await StartAsync();
        var scene = await TakeSceneAsync(host);
        await host.SyncLibraryAsync();
        var link = Assert.Single(WhisparrSyncHost.LinksIn(host.LibraryFolder));
        var movie = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        const string Renamed = "/arrived/A Kite Day.mp4";
        await MergeAsync(host, scene, movie, SceneArrives, Renamed, Seen.AfterTheRename);
        File.Delete(host.LibraryFolder + Renamed);
        await File.WriteAllTextAsync(host.LibraryFolder + Renamed, "the copy on the other drive", Ct);
        await host.EndLibraryScanAsync();

        Assert.Equal(NothingFound, await RunAsync(host));

        Assert.True(IsMonitored(host.Whisparr.SceneRow("a")));
        Assert.Equal([link], WhisparrSyncHost.LinksIn(host.LibraryFolder));
    }

    // The history still names the import of a video that the user deleted. Whisparr can have given the movie
    // another id since its download.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADeletedMovieDoesNotComeBackFromTheHistoryAndANewDownloadOfItIsImportedWithItsDetails(
        bool hasAnotherId)
    {
        await using var host = await StartAsync(clock: new MovableClock(DateTimeOffset.UtcNow));
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        if (hasAnotherId)
        {
            WhisparrDouble.NamesMovie(movie, 4711, "PK7");
            WhisparrDouble.NamesMovie(
                Assert.Single(host.Whisparr.History)!["movie"]!.AsObject(), 4711, "PK7");
        }

        await ForgetAsync(host, video);
        await ReportAsync(host, "deleted", video);
        await RunAsync(host);

        await worker.PassAsync();
        Assert.DoesNotContain(await host.FilesAsync(), file => file.Path == host.LibraryFolder + Arrives);

        var again = await host.TakeMovieAsync(movie, "/film/again.mp4");
        Assert.Equal("The Paper Kite", (await host.VideoAsync(again)).Title);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<WhisparrSyncHost> StartAsync(
        DeletedFileBehavior behavior = DeletedFileBehavior.Unmonitor, TimeProvider? clock = null)
    {
        var host = await WhisparrSyncHost.StartSetUpAsync(
            clock ?? new WaitingClock { Ahead = TimeSpan.FromHours(2) });
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with { DeletedFileBehavior = behavior });
        await host.HoldSetupAsync();
        return host;
    }

    /// <summary>A movie with the id of a scene, and the video of that scene, both downloaded.</summary>
    private static async Task<(int Movie, int Scene)> MovieAndSceneAsync(WhisparrSyncHost host)
    {
        var movie = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        var scene = await TakeSceneAsync(host);
        await host.GiveSceneIdAsync(movie, "a");
        return (movie, scene);
    }

    private static async Task<int> TakeSceneAsync(WhisparrSyncHost host, string below = SceneArrives)
    {
        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "a", WhisparrDouble.RootFolder + below, DateTimeOffset.UtcNow));
        return Assert.Single(await host.FilesAsync(), file => file.Path == host.LibraryFolder + below).VideoId!.Value;
    }

    /// <summary>When Cove reports the video that a merge deleted.</summary>
    public enum Seen
    {
        BeforeTheRename,
        AfterTheRename,
        WithTheJobBeforeTheKeptOne,
    }

    /// <summary>As Cove merges with Renamer on: the kept video is reported once its new file is renamed.</summary>
    private static async Task MergeAsync(
        WhisparrSyncHost host, int gone, int kept, string below, string renamed, Seen deleted)
    {
        var file = (await host.Library.FileAtAsync(host.LibraryFolder + below))!.Value;
        await host.Library.ChangeAsync<VideoFile>(file, row => row.VideoId = kept);
        await ForgetAsync(host, gone);
        if (deleted is Seen.BeforeTheRename)
        {
            await ReportAsync(host, "deleted", gone);
        }

        File.Move(host.LibraryFolder + below, host.LibraryFolder + renamed);
        await host.Library.ChangeAsync<VideoFile>(file, row => row.Basename = Path.GetFileName(renamed));
        if (deleted is not Seen.BeforeTheRename)
        {
            await ReportAsync(host, "deleted", gone);
        }

        if (deleted is Seen.WithTheJobBeforeTheKeptOne)
        {
            await host.RunJobsAsync();
        }

        await ReportAsync(host, "updated", kept);
    }

    private static async Task DeleteAsync(WhisparrSyncHost host, int video, string below = Arrives)
    {
        await ForgetAsync(host, video);
        File.Delete(host.LibraryFolder + below);
        await ReportAsync(host, "deleted", video);
    }

    private static async Task ForgetAsync(WhisparrSyncHost host, int video)
    {
        await using var db = host.NewContext();
        await db.VideoFiles.Where(file => file.VideoId == video).ExecuteDeleteAsync(Ct);
        Assert.Equal(1, await db.Videos.Where(row => row.Id == video).ExecuteDeleteAsync(Ct));
    }

    private static Task ReportAsync(WhisparrSyncHost host, string what, int video)
        => host.Extension.OnEventAsync(new ExtensionEvent("video." + what, "video", video), Ct);

    private static async Task<string> RunAsync(WhisparrSyncHost host)
        => (await host.RunJobsAsync()).Summaries[^1];

    private static async Task AssertNothingIsRememberedAsync(WhisparrSyncHost host)
    {
        await using var db = host.NewContext();
        Assert.Empty(await db.Set<DownloadedFileEntity>().ToListAsync(Ct));
        Assert.Empty(await db.Set<DownloadedMovieEntity>().ToListAsync(Ct));
    }

    private static bool IsMonitored(JsonObject row) => row["monitored"]!.GetValue<bool>();
}
