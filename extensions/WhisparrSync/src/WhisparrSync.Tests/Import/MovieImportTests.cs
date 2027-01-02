using Cove.Core.Entities;
using Cove.Core.Enums;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Options;
using WhisparrSync.Research;
using WhisparrSync.Setup;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// A feature movie is one video in Cove. Its id names no scene, so nothing may ever read it as one.
public sealed class MovieImportTests
{
    private const string Arrives = "/film/kite.mp4";

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);

    // The webhook and the history describe the movie in different members.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMovieArrivesAsOneVideoWithWhatTheDeliverySaysOfItAndNoIdOfAScene(bool webhookIsLost)
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var delivery = host.DownloadsMovie(host.Whisparr.HoldsMovie());
        if (webhookIsLost)
        {
            await worker.PassAsync();
        }
        else
        {
            await host.DeliverTakenAsync(delivery);
        }

        var video = await VideoAsync(host);

        Assert.Equal(
            ("The Paper Kite", new DateOnly(2021, 5, 6), DatePrecision.Day, "Two friends look for a kite."),
            (video.Title, video.Date, video.DatePrecision, video.Details));
        Assert.Equal("https://movies.example.test/paper-kite", Assert.Single(video.Urls).Url);
        Assert.Empty(video.RemoteIds);
        Assert.Empty(host.Metadata.Merged);
    }

    // Whisparr says nothing a second time, so what it reports now has to come from its history later.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADownloadReportedWhileCoveDoesNotUseWhisparrIsImportedAndNotedLater(bool whisparrIsOff)
    {
        const string SceneArrives = "/arrived/scene.mp4";
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var movie = host.DownloadsMovie(host.Whisparr.HoldsMovie());
        host.Whisparr.Holds(host.Whisparr.Knows("a"));
        var scene = host.Whisparr.Downloads("a", WhisparrDouble.RootFolder + SceneArrives, host.Clock.GetUtcNow());
        host.Whisparr.Unreachable = whisparrIsOff;
        host.Whisparr.SystemStatus["version"] =
            whisparrIsOff ? WhisparrDouble.SupportedVersion : WhisparrDouble.TooOldVersion;

        host.Clock.Advance(SetupReadingHold.Lifetime);
        await host.DeliverTakenAsync(movie);
        await host.DeliverTakenAsync(scene);
        await worker.PassAsync();
        Assert.Empty(host.Scans.Imported);

        host.Whisparr.Unreachable = false;
        host.Whisparr.SystemStatus["version"] = WhisparrDouble.SupportedVersion;
        await worker.PassAsync();

        Assert.Equal("The Paper Kite", (await VideoAsync(host)).Title);
        Assert.Contains(await host.FilesAsync(), file => file.Path == host.LibraryFolder + SceneArrives);
        await using var db = host.NewContext();
        Assert.Single(await db.Set<DownloadedMovieEntity>().ToListAsync(Ct));
        Assert.Equal(
            [host.LibraryFolder + SceneArrives, host.LibraryFolder + Arrives],
            (await db.Set<DownloadedFileEntity>().ToListAsync(Ct)).Select(row => row.Path).Order());
    }

    // The scene would be held back until Cove has its metadata server.
    [Fact]
    public async Task AMovieNeedsNoMetadataServerInCove()
    {
        await using var host = await StartAsync();
        host.Configuration.Scraping.MetadataServers.Clear();

        await host.TakeMovieAsync(host.Whisparr.HoldsMovie());

        Assert.Equal("The Paper Kite", (await VideoAsync(host)).Title);
    }

    // Whisparr's webhook has only the names of the credits, so they come with the history.
    [Fact]
    public async Task TheStudioAndThePerformersCoveHasUnderTheSameIdAreAddedByTheHistoryAndNoneIsCreated()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var studio = await host.Library.StudioAsync(WhisparrDouble.MovieStudio);
        var performer = await host.Library.PerformerAsync(WhisparrDouble.MoviePerformer);
        await host.Library.PerformerAsync("of nobody in the movie");
        var movie = host.Whisparr.HoldsMovie();
        movie["performerForeignIds"]!.AsArray().Add("not in Cove");
        await host.TakeMovieAsync(movie);
        Assert.Null((await VideoAsync(host)).StudioId);

        await worker.PassAsync();

        var video = await VideoAsync(host);
        Assert.Equal(studio, video.StudioId);
        Assert.Equal(performer, Assert.Single(video.VideoPerformers).PerformerId);
        await using var db = host.NewContext();
        Assert.Equal((1, 2), (await db.Set<Studio>().CountAsync(Ct), await db.Set<Performer>().CountAsync(Ct)));
    }

    [Fact]
    public async Task AStudioOrPerformerThatCoveHasTwiceOrUnderAnotherSourceIsNotLinked()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await host.Library.StudioAsync(WhisparrDouble.MovieStudio, "https://theporndb.net/graphql");
        await host.Library.PerformerAsync(WhisparrDouble.MoviePerformer);
        await host.Library.PerformerAsync(WhisparrDouble.MoviePerformer);
        host.DownloadsMovie(host.Whisparr.HoldsMovie());

        await worker.PassAsync();

        var video = await VideoAsync(host);
        Assert.Null(video.StudioId);
        Assert.Empty(video.VideoPerformers);
    }

    // Each later pass reads the newest import again, and a better copy is one more delivery.
    [Fact]
    public async Task WhatTheUserRemovesAfterTheHistoryCheckStaysRemoved()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await host.Library.PerformerAsync(WhisparrDouble.MoviePerformer);
        var movie = host.Whisparr.HoldsMovie();
        var id = await host.TakeMovieAsync(movie);
        await worker.PassAsync();
        Assert.Single((await VideoAsync(host)).VideoPerformers);
        await using (var db = host.NewContext())
        {
            await db.Set<VideoPerformer>().ExecuteDeleteAsync(Ct);
            await db.Set<VideoUrl>().ExecuteDeleteAsync(Ct);
        }

        await host.Library.ChangeAsync<Video>(id, video => video.Details = null);

        await worker.PassAsync();
        await host.TakeMovieAsync(movie, "/film/larger.mp4");
        await worker.PassAsync();

        var after = await VideoAsync(host);
        Assert.Empty(after.VideoPerformers);
        Assert.Empty(after.Urls);
        Assert.Null(after.Details);
    }

    [Fact]
    public async Task WhatTheUserFillsInBeforeTheHistoryCheckStays()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await host.Library.StudioAsync(WhisparrDouble.MovieStudio);
        await host.Library.PerformerAsync(WhisparrDouble.MoviePerformer);
        var own = await host.Library.StudioAsync("the user's own");
        var id = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        await host.Library.ChangeAsync<Video>(id, video =>
        {
            video.Title = "A title of my own";
            video.Details = "Details of my own";
            video.Date = new DateOnly(2001, 2, 3);
            video.StudioId = own;
        });

        await worker.PassAsync();

        var after = await VideoAsync(host);
        Assert.Single(after.VideoPerformers);
        Assert.Equal(
            ("A title of my own", "Details of my own", new DateOnly(2001, 2, 3), own),
            (after.Title, after.Details, after.Date, after.StudioId));
    }

    // The user or Renamer can rename the file before the history is read.
    [Fact]
    public async Task ARenameBeforeTheHistoryCheckDoesNotLoseTheStudioAndThePerformers()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var studio = await host.Library.StudioAsync(WhisparrDouble.MovieStudio);
        var video = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        await RenameAsync(host, "The Paper Kite.mp4");
        await ReportAsync(host, video);

        await worker.PassAsync();

        Assert.Equal(studio, (await VideoAsync(host)).StudioId);
        Assert.Empty(await host.RefusedAsync());
    }

    [Theory]
    [InlineData(UpgradeBehavior.Add, 2)]
    [InlineData(UpgradeBehavior.Replace, 1)]
    public async Task ABetterCopyGoesToTheSameVideo(UpgradeBehavior behavior, int files)
    {
        await using var host = await StartAsync(behavior);
        var movie = host.Whisparr.HoldsMovie();
        var first = await host.TakeMovieAsync(movie);
        if (behavior is UpgradeBehavior.Replace)
        {
            // As Whisparr does before it reports the better copy.
            File.Delete(host.LibraryFolder + Arrives);
        }

        Assert.Equal(first, await host.TakeMovieAsync(movie, "/film/larger.mp4"));

        Assert.Equal(files, (await host.FilesAsync()).Count(file => file.VideoId == first));
    }

    // Whisparr gives a movie from TMDb another id once ThePornDB has it too.
    [Fact]
    public async Task ABetterCopyGoesToTheSameVideoWhereWhisparrGaveTheMovieAnotherId()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie(4711);
        var first = await host.TakeMovieAsync(movie);
        WhisparrDouble.NamesMovie(movie, 4711, "PK7");

        Assert.Equal(first, await host.TakeMovieAsync(movie, "/film/larger.mp4"));
    }

    // Whisparr reports each part of a movie on its own. The next part would otherwise take the one before
    // it off the video, again with every pass.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithReplaceAMovieInTwoFilesKeepsBoth(bool webhooksAreLost)
    {
        await using var host = await StartAsync(UpgradeBehavior.Replace);
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var movie = host.Whisparr.HoldsMovie();
        foreach (var part in new[] { "/film/kite-1.mp4", "/film/kite-2.mp4" })
        {
            var delivery = host.DownloadsMovie(movie, part);
            if (!webhooksAreLost)
            {
                await host.DeliverTakenAsync(delivery);
            }
        }

        await worker.PassAsync();
        await worker.PassAsync();

        var parts = (await host.FilesAsync())
            .Where(file => file.Path.Contains("/film/", StringComparison.Ordinal))
            .Select(file => file.VideoId)
            .ToList();
        Assert.Equal(2, parts.Count);
        Assert.NotNull(Assert.Single(parts.Distinct()));
    }

    // A part that arrives says nothing about the other one.
    [Fact]
    public async Task APartOfAMovieThatDidNotArriveStaysListedWhenTheNextOneDoes()
    {
        await using var host = await StartAsync();
        var movie = host.Whisparr.HoldsMovie();
        var first = host.DownloadsMovie(movie, "/film/kite-1.mp4");
        File.Delete(host.LibraryFolder + "/film/kite-1.mp4");
        await host.DeliverTakenAsync(first);

        await host.DeliverTakenAsync(host.DownloadsMovie(movie, "/film/kite-2.mp4"));

        Assert.Equal(
            WhisparrDouble.RootFolder + "/film/kite-1.mp4", Assert.Single(await host.RefusedAsync()).Path);
    }

    // They are two records also where the ids are spelled the same.
    [Fact]
    public async Task ASceneAndAMovieWithTheSameIdAreTwoVideos()
    {
        await using var host = await StartAsync();
        var movie = await host.TakeMovieAsync(host.Whisparr.HoldsMovie(4711));
        host.Whisparr.Scenes.Clear();

        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            "4711", WhisparrDouble.RootFolder + "/arrived/scene.mp4", host.Clock.GetUtcNow()));

        var scene = (await host.ArrivedAsync()).VideoId!.Value;
        Assert.NotEqual(movie, scene);
        Assert.Equal("4711", Assert.Single((await host.VideoAsync(scene)).RemoteIds).RemoteId);
        Assert.Empty((await host.VideoAsync(movie)).RemoteIds);
    }

    // Whisparr can download the scene whose id the user, a merge or Cove's Identify gave the movie. With
    // Replace, the file of the movie would go off its video.
    [Theory]
    [InlineData(UpgradeBehavior.Add, false)]
    [InlineData(UpgradeBehavior.Add, true)]
    [InlineData(UpgradeBehavior.Replace, false)]
    [InlineData(UpgradeBehavior.Replace, true)]
    public async Task TheDownloadOfASceneLeavesAMovieWithItsIdAlone(UpgradeBehavior behavior, bool coveHasTheScene)
    {
        await using var host = await StartAsync(behavior);
        var movie = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        await host.GiveSceneIdAsync(movie);
        int? own = null;
        if (coveHasTheScene)
        {
            own = await host.Library.SceneAsync(ExampleLibrary.OwnedScene);
            await host.AddFileAsync(host.LibraryFolder + "/owned/scene.mp4", own.Value);
        }

        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            ExampleLibrary.OwnedScene, WhisparrDouble.RootFolder + "/arrived/scene.mp4", host.Clock.GetUtcNow()));

        var scene = (await host.ArrivedAsync()).VideoId!.Value;
        Assert.NotEqual(movie, scene);
        Assert.Equal(own ?? scene, scene);
        Assert.Equal(
            host.LibraryFolder + Arrives,
            Assert.Single(await host.FilesAsync(), file => file.VideoId == movie).Path);
    }

    // Research could take a movie for one of its scenes, and Cove would then store the id of that scene.
    [Fact]
    public async Task AMovieGetsItsPreviewsAndIsNotResearched()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await host.TakeMovieAsync(host.Whisparr.HoldsMovie());

        await worker.WakeAsync();
        await worker.WakeAsync();

        Assert.Equal([host.LibraryFolder + Arrives], Assert.Single(host.Scans.Started)!.Paths);
        Assert.Empty(host.Research.Started);
        await using var db = host.NewContext();
        Assert.Empty(await db.Set<FileToResearchEntity>().ToListAsync(Ct));
    }

    // No link keeps the name that Whisparr looks for, so nothing here may have the file renamed.
    [Fact]
    public async Task WithRenamerActiveAMovieRaisesNoUpdateAndStartsNoLinkJob()
    {
        await using var host = await StartAsync();
        host.Renamer.Install();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await host.TakeMovieAsync(host.Whisparr.HoldsMovie());

        await worker.PassAsync();
        await worker.WakeAsync();

        Assert.Empty(host.Renamer.Events);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // The user, a merge or Cove's Identify can give the video the id of a scene. Its file is still the movie.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALibrarySyncAddsAndLinksNothingForAMovie(bool hasTheIdOfAScene)
    {
        await using var host = await StartAsync();
        await host.HoldSetupAsync();
        await MovieOfAStudioAsync(host, hasTheIdOfAScene);

        await host.SyncLibraryAsync(alsoMonitor: true);

        AssertNoSceneWasTouched(host);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheJobsOfAStudioAddAndLinkNothingForAMovieAndMissNoIdOnIt(bool hasTheIdOfAScene)
    {
        await using var host = await StartAsync();
        await host.HoldSetupAsync();
        var studio = await MovieOfAStudioAsync(host, hasTheIdOfAScene);

        var linked = (await host.LinkEntityAsync(coveId: studio)).Summaries[^1];
        await host.PostRawAsync($"entity/studio/{studio}/sync-scenes");
        await host.RunJobsAsync();

        Assert.DoesNotContain("no ID", linked, StringComparison.Ordinal);
        AssertNoSceneWasTouched(host);
    }

    [Fact]
    public async Task ASceneIsLinkedWithoutTheFileOfAMovieThatHasItsId()
    {
        await using var host = await StartAsync();
        await host.HoldSetupAsync();
        await MovieOfAStudioAsync(host, hasTheIdOfAScene: true);
        await host.AddFileAsync(
            host.LibraryFolder + "/owned/scene.mp4", await host.Library.SceneAsync(ExampleLibrary.OwnedScene));

        await host.SyncLibraryAsync();

        var scene = host.Whisparr.SceneRow(ExampleLibrary.OwnedScene)["id"]!.GetValue<int>();
        Assert.Equal(
            WhisparrDouble.RootFolder + "/owned/scene.mp4",
            Assert.Single(host.Whisparr.SceneFiles, file => file["movieId"]!.GetValue<int>() == scene)["path"]!
                .GetValue<string>());
        await using var db = host.NewContext();
        Assert.Equal(
            host.LibraryFolder + "/owned/scene.mp4",
            (await db.Set<DownloadedFileEntity>().SingleAsync(row => row.RemoteId == ExampleLibrary.OwnedScene, Ct)).Path);
    }

    // The page lists the file with a Try again, and the delivery that is kept has no details in it.
    [Fact]
    public async Task TryAgainImportsAMovieWithItsDetails()
    {
        await using var host = await StartAsync();
        await MissedAsync(host);
        var listed = Assert.Single(Assert.Single((await BannerAsync(host)).Roots).NewestPaths);
        Assert.Equal((true, true), (listed.CanRetry, listed.HasSceneId));
        PutBack(host);

        var tried = await TryAgainAsync(host);

        Assert.Equal(ImportRetryOutcome.InLibrary, tried.Outcome);
        Assert.Empty(tried.Banner.Roots);
        var video = await VideoAsync(host);
        Assert.Equal(("The Paper Kite", 0), (video.Title, video.RemoteIds.Count));
    }

    // Imported without its movie, the file would be a video of its own from then on.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TryAgainLeavesTheFileListedWhereWhisparrDoesNotSayWhichMovieItIs(bool whisparrIsOff)
    {
        await using var host = await StartAsync();
        await MissedAsync(host);
        PutBack(host);
        host.Whisparr.Unreachable = whisparrIsOff;
        host.Whisparr.Scenes.Clear();

        var tried = await TryAgainAsync(host);

        Assert.Equal(ImportRetryOutcome.Refused, tried.Outcome);
        Assert.Single(Assert.Single(tried.Banner.Roots).NewestPaths);
        Assert.Empty(host.Scans.Imported);
    }

    // The page draws the list that Try again answers with.
    [Fact]
    public async Task ATryAgainThatFailsDoesNotBringBackAListDismissedMeanwhile()
    {
        await using var host = await StartAsync();
        await MissedAsync(host);
        host.Whisparr.Scenes.Clear();
        var held = host.Whisparr.HoldBack(HttpMethod.Post, "movie/list");

        var trying = TryAgainAsync(host);
        await held.Asked;
        await host.PostAsync<ImportBannerView>("import/banner/dismiss", await BannerAsync(host));
        held.Release();

        var tried = await trying;
        Assert.Equal(ImportRetryOutcome.Refused, tried.Outcome);
        Assert.Empty(tried.Banner.Roots);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<WhisparrSyncHost> StartAsync(UpgradeBehavior behavior = UpgradeBehavior.Add)
    {
        var host = await WhisparrSyncHost.StartSetUpAsync(new MovableClock(Now));
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with { UpgradeBehavior = behavior });
        return host;
    }

    // The one video that has a file in the folder of the movie.
    private static async Task<Video> VideoAsync(WhisparrSyncHost host)
        => await host.MovieVideoAsync(Assert.Single((await host.FilesAsync())
            .Where(file => file.Path.Contains("/film/", StringComparison.Ordinal))
            .Select(file => file.VideoId!.Value)
            .Distinct()));

    private static async Task RenameAsync(WhisparrSyncHost host, string name)
    {
        File.Move(host.LibraryFolder + Arrives, host.LibraryFolder + "/film/" + name);
        await host.Library.ChangeAsync<VideoFile>(
            (await host.Library.FileAtAsync(host.LibraryFolder + Arrives))!.Value, file => file.Basename = name);
    }

    /// <summary>A movie on a video of a studio that Whisparr has. Answers the studio.</summary>
    private static async Task<int> MovieOfAStudioAsync(WhisparrSyncHost host, bool hasTheIdOfAScene)
    {
        var movie = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio);
        var studio = await host.AddStudioAsync(ExampleLibrary.Studio, monitored: true);
        await host.Library.ChangeAsync<Video>(movie, video => video.StudioId = studio);
        if (hasTheIdOfAScene)
        {
            await host.GiveSceneIdAsync(movie);
        }

        host.Whisparr.Forget();
        return studio;
    }

    // A job can still have Whisparr read the scenes of the studio, or list a performer.
    private static void AssertNoSceneWasTouched(WhisparrSyncHost host)
    {
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Route.StartsWith("movie", StringComparison.Ordinal));
        Assert.DoesNotContain(
            host.Whisparr.Writes, sent => sent.Json?["name"]?.GetValue<string>() == "ManualImport");
    }

    private static Task ReportAsync(WhisparrSyncHost host, int video)
        => host.Extension.OnEventAsync(new ExtensionEvent("video.updated", "video", video), Ct);

    /// <summary>Has Whisparr report a movie whose file Cove does not find.</summary>
    private static async Task MissedAsync(WhisparrSyncHost host)
    {
        var delivery = host.DownloadsMovie(host.Whisparr.HoldsMovie());
        File.Move(host.LibraryFolder + Arrives, host.LibraryFolder + "/elsewhere.mp4");
        await host.DeliverTakenAsync(delivery);
    }

    private static void PutBack(WhisparrSyncHost host)
        => File.Move(host.LibraryFolder + "/elsewhere.mp4", host.LibraryFolder + Arrives);

    private static Task<ImportBannerView> BannerAsync(WhisparrSyncHost host)
        => host.GetAsync<ImportBannerView>("import/banner");

    private static Task<ImportRetryResult> TryAgainAsync(WhisparrSyncHost host)
        => host.PostAsync<ImportRetryResult>(
            "import/banner/retry", new ImportRetryRequest(WhisparrDouble.RootFolder, WhisparrDouble.RootFolder + Arrives));
}
