using System.Text.Json.Nodes;
using Cove.Core.Entities;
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

    private const string NotConfirmed = "0 files linked, 1 movie not confirmed by Whisparr.";

    [Theory]
    [InlineData("/film/The Paper Kite.mp4")]
    [InlineData("/elsewhere/film/kite.mp4")]
    [InlineData("/elsewhere/Film/The Paper Kite.mp4")]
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

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/film/kite.mp4");

        Assert.Equal("1 file linked.", await RunAsync(host));
        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/film/kite.mp4"], FilesOf(host, movie));
    }

    // Other videos can come to such a folder later. Whisparr would take them for the movie, and delete them with
    // its folder.
    [Theory]
    [InlineData("/studio/kite.mp4")]
    [InlineData("/film/below/kite.mp4")]
    public async Task AMovieNeverGetsAFolderWithAnotherName(string to)
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        var before = movie["path"]!.GetValue<string>();

        await host.MoveInCoveAsync(video, host.LibraryFolder + to);

        Assert.Equal(OutOfReach, await RunAsync(host));
        Assert.Equal(before, movie["path"]!.GetValue<string>());
        Assert.False(IsMonitored(movie));

        host.Whisparr.Forget();
        await ReportAsync(host, video);
        await host.EndLibraryScanAsync();
        await host.RunJobsAsync();
        Assert.Empty(host.Whisparr.Writes);
    }

    // Renamer moves the file first and saves its new name after that.
    [Fact]
    public async Task AMovieStaysMonitoredWhenItsFileIsRenamedAgainWhileTheJobRuns()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        var first = host.LibraryFolder + "/film/first.mp4";
        var second = host.LibraryFolder + "/film/second.mp4";
        await host.MoveInCoveAsync(video, first);
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Route.EndsWith("command", StringComparison.Ordinal) && File.Exists(first))
            {
                File.Move(first, second);
            }

            return Task.CompletedTask;
        };

        await host.RunJobsAsync();
        Assert.True(File.Exists(second));
        Assert.True(IsMonitored(movie));

        await host.Library.ChangeAsync<VideoFile>(
            (await host.Library.FileAtAsync(first))!.Value, row => row.Basename = "second.mp4");
        await ReportAsync(host, video);
        await host.RunJobsAsync();

        Assert.True(IsMonitored(movie));
        Assert.Equal([WhisparrDouble.RootFolder + "/film/second.mp4"], FilesOf(host, movie));
    }

    [Fact]
    public async Task AMovieIsUnmonitoredWhenWhisparrRefusesTheFolder()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        host.Whisparr.Holds(host.Whisparr.Knows("a"))["path"] = WhisparrDouble.RootFolder + "/shared/film";

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/shared/film/kite.mp4");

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
    [Theory]
    [InlineData("/elsewhere/film", true)]
    [InlineData("/studio", false)]
    public async Task AMovieInSeveralFilesIsFollowedToo(string folder, bool isUsed)
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        await host.MoveInCoveAsync(video, $"{host.LibraryFolder}{folder}/kite.mp4");
        var second = await host.AddFileAsync($"{host.LibraryFolder}{folder}/kite part 2.mp4", video);
        AlsoRecords(host, movie, "kite part 2.mp4", new FileInfo(second).Length);

        Assert.Equal(isUsed ? "1 file linked." : OutOfReach, await RunAsync(host));
        Assert.Equal(isUsed, IsMonitored(movie));
        Assert.Equal(isUsed ? 2 : 0, FilesOf(host, movie).Length);
        Assert.False(await IsStillToTellAsync(host));
    }

    // The movie can be gone from the video, and only the file of a merged scene left.
    [Fact]
    public async Task AMovieStaysMonitoredWhileWhisparrHasAnotherFile()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        var before = Assert.Single(FilesOf(host, movie));
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/kite.mp4");
        await File.WriteAllTextAsync(host.LibraryFolder + before[WhisparrDouble.RootFolder.Length..], "another copy", Ct);
        movie["movieFile"]!["size"] = 987_654;

        Assert.Equal("No file had to change.", await RunAsync(host));
        Assert.Equal([before], FilesOf(host, movie));
        Assert.True(IsMonitored(movie));
        Assert.False(await IsStillToTellAsync(host));
    }

    // Whisparr does not look for its files while the root folder is empty.
    [Fact]
    public async Task AMovieIsUnmonitoredAlsoWhileWhisparrDoesNotSeeThatItsFileMoved()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        host.Whisparr.ReadsFoldersWhenAsked = false;

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/studio/kite.mp4");

        Assert.Equal(OutOfReach, await RunAsync(host));
        Assert.False(IsMonitored(movie));
    }

    [Fact]
    public async Task AMovieIsUnmonitoredWhenWhisparrFindsNoFileForIt()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        movie["movieFile"]!["size"] = 987_654;

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/studio/kite.mp4");

        Assert.Equal(OutOfReach, await RunAsync(host));
        Assert.False(IsMonitored(movie));
    }

    // While the drive is away, nothing says that Whisparr cannot use the file.
    [Fact]
    public async Task AMovieStaysMonitoredWhileItsDriveIsAway()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        var to = host.LibraryFolder + "/elsewhere/film/kite.mp4";
        await host.MoveInCoveAsync(video, to);
        File.Move(to, to + "-away");

        Assert.Equal("Some files were not linked, because they are not on disk.", await RunAsync(host));
        Assert.True(IsMonitored(movie));

        File.Move(to + "-away", to);
        await host.EndLibraryScanAsync();
        await RunAsync(host);
        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/film/kite.mp4"], FilesOf(host, movie));
        Assert.True(IsMonitored(movie));
    }

    // Whisparr accepts an import and does it later.
    [Fact]
    public async Task AMovieWhoseImportFailsInWhisparrGetsItsFileAfterTheNextScan()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        host.Whisparr.LosesFile("4711");
        host.Whisparr.FailsImports = true;
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/film/kite.mp4");
        await RunAsync(host);
        Assert.Empty(FilesOf(host, movie));

        host.Whisparr.FailsImports = false;
        await host.EndLibraryScanAsync();
        await RunAsync(host);
        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/film/kite.mp4"], FilesOf(host, movie));

        await host.EndLibraryScanAsync();
        await RunAsync(host);
        Assert.False(await IsStillToTellAsync(host));
    }

    // An import that was accepted can still run, or can have failed.
    [Fact]
    public async Task AMovieStaysMonitoredWhileNothingTellsWhichOfTwoFilesItIs()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        host.Whisparr.LosesFile("4711");
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/film/kite.mp4");
        await host.AddFileAsync(host.LibraryFolder + "/other/scene.mp4", video);

        Assert.Equal("No file had to change.", await RunAsync(host));

        Assert.True(IsMonitored(movie));
        Assert.True(await IsStillToTellAsync(host));
    }

    [Theory]
    [InlineData("the library path", "/film", "Nothing under ")]
    [InlineData("the movie", "/film", NotConfirmed)]
    [InlineData("the import", "/film", NotConfirmed)]
    [InlineData("the file it had", "/studio", NotConfirmed)]
    [InlineData("the end of its read", "/studio", NotConfirmed)]
    public async Task AMovieStaysMonitoredWhileWhisparrDoesNotAnswerAbout(string what, string folder, string said)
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
        if (what == "the import")
        {
            host.Whisparr.LosesFile("4711");
        }
        else
        {
            movie["movieFile"]!["size"] = 987_654;
        }

        host.Whisparr.Answering = sent => IsAboutIt(sent) ? WhisparrDouble.Error() : null;

        await host.MoveInCoveAsync(video, $"{second}{folder}/kite.mp4");

        Assert.StartsWith(said, await RunAsync(host), StringComparison.Ordinal);
        Assert.True(IsMonitored(movie));
        Assert.True(await IsStillToTellAsync(host));

        bool IsAboutIt(SentRequest sent)
            => what switch
            {
                "the movie" => sent.Method == HttpMethod.Put,
                "the import" => IsCommand(sent, "ManualImport"),
                "the file it had" => IsCommand(sent, "RescanMovie"),
                "the end of its read" => sent.Method == HttpMethod.Get
                    && sent.Route.StartsWith("command/", StringComparison.Ordinal),
                _ => sent.Query("path")?.StartsWith(Second, StringComparison.Ordinal) is true,
            };

        static bool IsCommand(SentRequest sent, string name)
            => sent.Is(HttpMethod.Post, "command") && sent.Json!["name"]!.GetValue<string>() == name;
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

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/film/kite.mp4");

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

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/film/kite.mp4");

        Assert.Equal(NotConfirmed, await RunAsync(host));
        Assert.True(await IsStillToTellAsync(host));

        host.Whisparr.Answering = null;
        host.Clock.Advance(SetupReadingHold.Lifetime);
        await RunningWorker.RunOnePassAsync(host);
        await host.RunJobsAsync();
        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/film/kite.mp4"], FilesOf(host, movie));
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
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/film/kite.mp4");
        await host.RunJobsAsync();
        host.Whisparr.Unreachable = false;
        await host.HoldSetupAsync();

        var sync = await host.SyncLibraryAsync();

        Assert.Contains("1 file linked", sync.Summaries[^1], StringComparison.Ordinal);
        Assert.DoesNotContain("moved to another folder", sync.Summaries[^1], StringComparison.Ordinal);
        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/film/kite.mp4"], FilesOf(host, movie));
        Assert.False(await IsStillToTellAsync(host));
    }

    // The walk over the scenes of the library leaves out the movies.
    [Fact]
    public async Task ALibrarySyncSaysThatTheFileOfAMovieIsNotOnDisk()
    {
        const string to = "/elsewhere/film/kite.mp4";
        await using var host = await StartAsync();
        var video = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        await host.RunJobsAsync();
        host.Whisparr.Unreachable = true;
        await host.MoveInCoveAsync(video, host.LibraryFolder + to);
        await host.RunJobsAsync();
        host.Whisparr.Unreachable = false;
        await host.HoldSetupAsync();
        File.Delete(host.LibraryFolder + to);

        var sync = await host.SyncLibraryAsync();

        Assert.Contains(
            "Some files were not linked, because they are not on disk.", sync.Summaries[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMovieDoesNotGoToAFolderWhereAnotherFileHasItsOldName()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        var before = movie["path"]!.GetValue<string>();

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/film/The Paper Kite.mp4");
        await host.AddFileAsync(host.LibraryFolder + "/elsewhere/film/kite.mp4", await host.Library.SceneAsync());
        await RunAsync(host);

        Assert.Equal(before, movie["path"]!.GetValue<string>());
        Assert.Empty(FilesOf(host, movie));
        Assert.False(IsMonitored(movie));
    }

    [Fact]
    public async Task AMovieDoesNotGoWhereItsOldNameIsTakenAlsoWhileACopyOfItHasThatName()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/copy/film/kite.mp4");
        var newest = await host.AddFileAsync(host.LibraryFolder + "/elsewhere/film/The Paper Kite.mp4", video);
        await using (var db = host.NewContext())
        {
            await db.VideoFiles.Where(file => file.Path == newest)
                .ExecuteUpdateAsync(file => file.SetProperty(row => row.Size, movie["movieFile"]!["size"]!.GetValue<long>()), Ct);
        }

        await host.AddFileAsync(host.LibraryFolder + "/elsewhere/film/kite.mp4", await host.Library.SceneAsync());
        await RunAsync(host);

        Assert.DoesNotContain("/elsewhere/film", movie["path"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    // The second file stands for the answer of a disk that ignores letter case.
    [Fact]
    public async Task AMovieIsFollowedToANewFolderWhereOnlyTheLetterCaseOfItsNameChanged()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();

        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/film/Kite.mp4");
        await File.WriteAllTextAsync(host.LibraryFolder + "/elsewhere/film/kite.mp4", "x", Ct);
        await RunAsync(host);

        Assert.EndsWith("/elsewhere/film", movie["path"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.True(IsMonitored(movie));
    }

    [Fact]
    public async Task AMovieThatIsRenamedInItsFolderIsFollowedWhereAnotherFileGetsItsOldName()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        var folder = host.LibraryFolder + "/film";

        await host.MoveInCoveAsync(video, folder + "/The Paper Kite.mp4");
        await host.AddFileAsync(folder + "/kite.mp4", await host.Library.SceneAsync());
        await RunAsync(host);

        Assert.Contains(FilesOf(host, movie), path => path.EndsWith("/The Paper Kite.mp4", StringComparison.Ordinal));
        Assert.True(IsMonitored(movie));
    }

    // A merge can leave one video for both, and the user can then delete one of the files.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhisparrIsToldOfEachOfTwoMoviesInOneVideo(bool keepsBoth)
    {
        await using var host = await StartAsync();
        var one = host.Whisparr.HoldsMovie();
        var other = host.Whisparr.HoldsMovie(tmdbId: 4712);
        var video = await host.TakeMovieAsync(one);
        var gone = await host.TakeMovieAsync(other, "/other/moth.mp4");
        await host.RunJobsAsync();
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/film/kite.mp4");
        await host.MoveInCoveAsync(gone, host.LibraryFolder + "/elsewhere/other/moth.mp4");
        await using (var db = host.NewContext())
        {
            await db.VideoFiles.Where(file => file.VideoId == gone)
                .ExecuteUpdateAsync(file => file.SetProperty(row => row.VideoId, video), Ct);
            await db.Set<Video>().Where(row => row.Id == gone).ExecuteDeleteAsync(Ct);
        }

        await ReportAsync(host, video);
        if (!keepsBoth)
        {
            await using var db = host.NewContext();
            await db.VideoFiles.Where(file => file.Basename == "moth.mp4").ExecuteDeleteAsync(Ct);
            File.Delete(host.LibraryFolder + "/elsewhere/other/moth.mp4");
            await ReportAsync(host, video);
        }

        await RunAsync(host);

        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/film/kite.mp4"], FilesOf(host, one));
        Assert.True(IsMonitored(one));
        Assert.Equal(keepsBoth, IsMonitored(other));
        if (keepsBoth)
        {
            Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/other/moth.mp4"], FilesOf(host, other));
        }

        Assert.False(await IsStillToTellAsync(host));
    }

    // The scene has a file of its own, and the video goes on being the movie.
    [Theory]
    [InlineData("/other/scene.mp4")]
    [InlineData("/other/film/scene.mp4")]
    public async Task TheFileOfAMergedSceneIsNotGivenToTheMovie(string ofTheScene)
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/film/kite.mp4");
        await host.AddFileAsync(host.LibraryFolder + ofTheScene, video);
        await using (var db = host.NewContext())
        {
            await db.VideoFiles.Where(file => file.Basename == "scene.mp4")
                .ExecuteUpdateAsync(file => file.SetProperty(row => row.Size, 987_654), Ct);
        }

        await RunAsync(host);

        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/film/kite.mp4"], FilesOf(host, movie));
    }

    // Whisparr takes every video in the folder of a movie for it, also the one of a scene.
    [Fact]
    public async Task AMovieIsFollowedWhereASecondFileOfItsVideoStaysInTheOldFolder()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/film/kite.mp4");
        var stays = await host.AddFileAsync(host.LibraryFolder + "/film/scene.mp4", video);
        AlsoRecords(host, movie, "scene.mp4", new FileInfo(stays).Length);

        Assert.Equal("1 file linked.", await RunAsync(host));
        Assert.Contains(WhisparrDouble.RootFolder + "/elsewhere/film/kite.mp4", FilesOf(host, movie));
        Assert.True(IsMonitored(movie));
    }

    [Theory]
    [InlineData("/studio", true)]
    [InlineData("/studio", false)]
    [InlineData("/elsewhere/film", false)]
    public async Task TheFileOfAMergedSceneIsNotGivenWhereItCanBeTakenForTheMovie(string folder, bool hasTheStatedSize)
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        await host.MoveInCoveAsync(video, host.LibraryFolder + folder + "/kite.mp4");
        await host.AddFileAsync(host.LibraryFolder + "/other/film/scene.mp4", video);
        if (!hasTheStatedSize)
        {
            movie["movieFile"]!["size"] = 987_654;
        }

        Assert.Equal(OutOfReach, await RunAsync(host));
        Assert.Empty(FilesOf(host, movie));
        Assert.False(IsMonitored(movie));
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

    // The entry of the movie then states the sum of both sizes.
    private static void AlsoRecords(WhisparrSyncHost host, JsonObject movie, string name, long size)
    {
        var record = movie["movieFile"]!.DeepClone().AsObject();
        record["id"] = 987;
        record["relativePath"] = name;
        record["path"] = movie["path"]!.GetValue<string>() + "/" + name;
        record["size"] = size;
        host.Whisparr.SceneFiles.Add(record);
        movie["sizeOnDisk"] = movie["movieFile"]!["size"]!.GetValue<long>() + size;
    }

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
