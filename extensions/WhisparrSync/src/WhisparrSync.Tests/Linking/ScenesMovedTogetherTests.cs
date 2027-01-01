using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

// A studio whose files were all renamed or moved since Whisparr got them.
public sealed class ScenesMovedTogetherTests
{
    private const int Many = ScenesMovedTogether.MostReadAlone + 4;

    [Theory]
    [InlineData("a link of the studio", "/owned")]
    [InlineData("a link of the studio", "/studio")]
    [InlineData("a library sync", "/owned")]
    [InlineData("a library sync", "/studio")]
    [InlineData("a scan", "/studio")]
    public async Task ManyScenesAreFoundWithOneReadOfEveryFolder(string run, string folder)
    {
        await using var host = await LinkedAsync(Many);
        await MoveAsync(host, Many, folder);

        var said = await RunAsync(host, run);

        Assert.Equal(
            [.. Enumerable.Repeat("one folder", ScenesMovedTogether.MostReadAlone), "every folder"], Reads(host));
        Assert.DoesNotContain("ManualImport", Commands(host));
        Assert.Equal(Expected(Many, folder), Recorded(host));
        Assert.Equal(
            (run, folder) switch
            {
                ("a library sync", "/studio") =>
                    $"Nothing was added. {Many} scenes already in Whisparr, {Many} moved to another folder. {Many} files linked.",
                ("a library sync", _) => $"Nothing was added. {Many} scenes already in Whisparr. {Many} files linked.",
                _ => $"{Many} files linked.",
            },
            said);
    }

    // As Renamer does it for a whole studio.
    [Theory]
    [InlineData("/owned")]
    [InlineData("/studio")]
    public async Task ManyFilesThatMoveInCoveAreFoundWithOneReadOfEveryFolder(string folder)
    {
        await using var host = await LinkedAsync(Many);
        await MoveInCoveAsync(host, Many, folder);

        Assert.Equal($"{Many} files linked.", (await host.RunJobsAsync()).Summaries[^1]);

        Assert.Equal(
            [.. Enumerable.Repeat("one folder", ScenesMovedTogether.MostReadAlone), "every folder"], Reads(host));
        Assert.DoesNotContain("ManualImport", Commands(host));
        Assert.Equal(Expected(Many, folder), Recorded(host));
    }

    // Whisparr would record the file for both scenes.
    [Fact]
    public async Task ASceneGetsNoFileBeforeTheOldSceneOfItsVideoGaveItUp()
    {
        await using var host = await LinkedAsync(Many);
        host.Whisparr.Holds(host.Whisparr.Knows(Id(99), ExampleLibrary.Studio), monitored: false);
        await MoveInCoveAsync(host, Many, "/studio");

        await using (var db = host.NewContext())
        {
            await db.Set<VideoRemoteId>().Where(id => id.VideoId == Many)
                .ExecuteUpdateAsync(id => id.SetProperty(row => row.RemoteId, Id(99)), Ct);
        }

        Assert.Equal($"{Many} files linked.", (await host.RunJobsAsync()).Summaries[^1]);

        Assert.Equal(Expected(Many, "/studio"), Recorded(host));
        Assert.False(host.Whisparr.SceneRow(Id(Many))["hasFile"]!.GetValue<bool>());
        Assert.True(host.Whisparr.SceneRow(Id(99))["hasFile"]!.GetValue<bool>());
    }

    // The read of every folder drops the record of each file that Whisparr has at an old place.
    [Fact]
    public async Task AMovieThatMovesWithManyScenesKeepsItsFiles()
    {
        await using var host = await LinkedAsync(Many);
        var movie = host.Whisparr.HoldsMovie();
        var video = await host.TakeMovieAsync(movie);
        await host.RunJobsAsync();
        host.Whisparr.Forget();
        await MoveInCoveAsync(host, Many, "/studio");
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/film/kite.mp4");

        await host.RunJobsAsync();

        Assert.Equal("every folder", Reads(host).Last());
        Assert.DoesNotContain("ManualImport", Commands(host));
        Assert.True(movie["hasFile"]!.GetValue<bool>());
        Assert.True(movie["monitored"]!.GetValue<bool>());
        Assert.Contains(WhisparrDouble.RootFolder + "/elsewhere/film/kite.mp4", Recorded(host));
    }

    // Whisparr lost the file before, so the read cannot drop it. The import can end at any time.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMovieThatWhisparrImportsDoesNotKeepTheScenesFromBeingMovedTogether(bool fails)
    {
        await using var host = await LinkedAsync(Many);
        var video = await host.TakeMovieAsync(host.Whisparr.HoldsMovie());
        await host.RunJobsAsync();
        host.Whisparr.Forget();
        host.Whisparr.LosesFile("4711");
        host.Whisparr.FailsImports = fails;
        await MoveInCoveAsync(host, Many, "/studio");
        await host.MoveInCoveAsync(video, host.LibraryFolder + "/elsewhere/film/kite.mp4");

        await host.RunJobsAsync();

        Assert.Contains("every folder", Reads(host));
        Assert.Superset(Expected(Many, "/studio").ToHashSet(), Recorded(host).ToHashSet());
    }

    // The sync first looks at every video that changed, and then at the library.
    [Fact]
    public async Task ASyncCountsEachMovedSceneOnce()
    {
        await using var host = await LinkedAsync(Many);
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Put ? WhisparrDouble.Error() : null;
        await MoveInCoveAsync(host, Many, "/studio");
        await host.RunJobsAsync();
        host.Whisparr.Answering = _ => null;

        Assert.StartsWith(
            $"Nothing was added. {Many} scenes already in Whisparr, {Many} moved to another folder.",
            (await host.SyncLibraryAsync()).Summaries[^1],
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASceneOutsideTheRunThatAlsoMovedKeepsItsRecord()
    {
        await using var host = await LinkedAsync(Many);
        var other = await AlsoLinkedAsync(host);
        await MoveAsync(host, Many, "/studio");
        await StartLinkAsync(host);
        await host.MoveInCoveAsync(other, host.LibraryFolder + "/elsewhere/other.mp4");

        await host.RunJobsAsync();

        Assert.Contains("every folder", Reads(host));
        Assert.DoesNotContain("ManualImport", Commands(host));
        Assert.Contains(WhisparrDouble.RootFolder + "/elsewhere/other.mp4", Recorded(host));
    }

    // Whisparr would drop the record of a file that it does not see, and download a monitored one again.
    [Theory]
    [InlineData("the file of a scene", false)]
    [InlineData("the file of a video that has no scene ID any more", false)]
    [InlineData("the file of a movie", false)]
    [InlineData("a copy that Whisparr does not have", true)]
    [InlineData("a file that Whisparr lost", true)]
    public async Task ScenesAreReadAloneWhileAFolderThatWhisparrHasAFileInIsAway(string away, bool isReadTogether)
    {
        await using var host = await LinkedAsync(Many);
        var movie = host.Whisparr.HoldsMovie();
        var folder = "/on another drive";
        if (away is "the file of a movie")
        {
            await host.TakeMovieAsync(movie);
            await host.RunJobsAsync();
            folder = "/film";
        }
        else if (away is "a copy that Whisparr does not have")
        {
            await host.AddFileAsync(host.LibraryFolder + folder + "/copy.mp4", await AlsoLinkedAsync(host));
        }
        else
        {
            await AlsoLinkedAsync(host, folder + "/other.mp4");
        }

        if (away is "the file of a video that has no scene ID any more")
        {
            await using var db = host.NewContext();
            await db.Set<VideoRemoteId>().Where(id => id.RemoteId == Id(50)).ExecuteDeleteAsync(Ct);
        }

        host.Whisparr.Forget();
        await MoveAsync(host, Many, "/studio");
        Directory.Delete(host.LibraryFolder + folder, recursive: true);
        if (away is "a file that Whisparr lost")
        {
            host.Whisparr.LosesFile(Id(50));
        }

        var others = Recorded(host).Where(path => !path.Contains("/before-", StringComparison.Ordinal)).ToList();
        await RunAsync(host, "a link of the studio");

        Assert.Equal(isReadTogether, Reads(host).Contains("every folder"));
        Assert.Equal(
            Expected(Many, "/studio").Concat(others).Order(StringComparer.Ordinal), Recorded(host));
    }

    // Each scene gives up its record first, so that Whisparr does not take the file of the other one for it.
    [Fact]
    public async Task ASceneThatStaysInItsFolderIsNotCountedAsMoved()
    {
        await using var host = await LinkedAsync(2);
        var first = $"{host.LibraryFolder}/owned/{Before(1)}";
        var second = $"{host.LibraryFolder}/owned/{Before(2)}";
        await using (var db = host.NewContext())
        {
            await db.VideoFiles.Where(file => file.VideoId != null)
                .ExecuteUpdateAsync(file => file.SetProperty(row => row.VideoId, row => 3 - row.VideoId), Ct);
        }

        Assert.Equal(
            "Nothing was added. 2 scenes already in Whisparr. 2 files linked.",
            (await host.SyncLibraryAsync()).Summaries[^1]);
        Assert.True(File.Exists(first) && File.Exists(second));
    }

    [Theory]
    [InlineData("a scene whose drive is away")]
    [InlineData("a movie")]
    public async Task ScenesAreReadAloneWhileAnotherFileWaits(string waiting)
    {
        await using var host = await LinkedAsync(Many);
        var movie = host.Whisparr.HoldsMovie();
        var other = waiting is "a movie" ? await host.TakeMovieAsync(movie) : await AlsoLinkedAsync(host);
        await host.RunJobsAsync();
        host.Whisparr.Forget();
        await MoveAsync(host, Many, "/studio");
        await StartLinkAsync(host);
        var to = host.LibraryFolder + "/elsewhere/film/kite.mp4";
        await host.MoveInCoveAsync(other, to);
        if (waiting is not "a movie")
        {
            File.Delete(to);
        }

        await host.RunJobsAsync();

        Assert.DoesNotContain("every folder", Reads(host));
        Assert.Equal(Many + 1, host.Whisparr.SceneFiles.Count);
        Assert.Superset(Expected(Many, "/studio").ToHashSet(), Recorded(host).ToHashSet());
    }

    // Renamer moves files while a library sync runs. A scan or a research moves none.
    [Theory]
    [InlineData("ext:com.alextomas955.renamer:rename", false)]
    [InlineData("ext:com.alextomas955.researchafterscan:research", true)]
    [InlineData("scan", true)]
    public async Task ScenesAreReadAloneWhileRenamerIsAtWork(string job, bool isReadTogether)
    {
        await using var host = await LinkedAsync(Many);
        await MoveAsync(host, Many, "/studio");
        host.Jobs.Holds(host.Jobs.Holding("another", job) with { Status = JobStatus.Running });

        await RunAsync(host, "a library sync");

        Assert.Equal(isReadTogether, Reads(host).Contains("every folder"));
        Assert.Equal(Expected(Many, "/studio"), Recorded(host));
    }

    // A sync goes on for a while between the first check and the read, and then also waits for the imports.
    [Fact]
    public async Task NoFolderIsReadTogetherWhereRenamerStartsMeanwhile()
    {
        await using var host = await LinkedAsync(Many);
        await MoveAsync(host, Many, "/studio");
        JsonObject? import = null;
        host.Whisparr.Answering = sent =>
        {
            if (!IsImportListReadAfterTheMoves(host, sent, Many))
            {
                return null;
            }

            if (import is null)
            {
                import = host.Whisparr.HoldsCommand("ManualImport", "files", 1, "queued");
            }
            else if (host.Whisparr.Commands.Remove(import))
            {
                host.Jobs.Holds(
                    host.Jobs.Holding("another", "ext:com.alextomas955.renamer:rename") with { Status = JobStatus.Running });
            }

            return null;
        };

        await RunAsync(host, "a library sync");

        Assert.NotNull(import);
        Assert.Equal(Enumerable.Repeat("one folder", Many), Reads(host));
        Assert.Equal(Expected(Many, "/studio"), Recorded(host));
    }

    // Its scene gives up the file in any case.
    [Fact]
    public async Task AFileThatWhisparrCannotUseDoesNotKeepTheOthersFromBeingMovedTogether()
    {
        await using var host = await LinkedAsync(Many);
        await MoveInCoveAsync(host, Many - 1, "/studio");
        await host.MoveInCoveAsync(Many, host.LibraryFolder + "/directly in the root folder.mp4");

        await host.RunJobsAsync();

        Assert.Contains("every folder", Reads(host));
        Assert.Equal(Expected(Many - 1, "/studio"), Recorded(host));
        Assert.False(host.Whisparr.SceneRow(Id(Many))["monitored"]!.GetValue<bool>());
    }

    // Whisparr answers a read that already runs with that one, which can be past the folders.
    [Fact]
    public async Task ThereIsASecondReadWhereWhisparrWasAlreadyReading()
    {
        await using var host = await LinkedAsync(Many);
        var older = host.Whisparr.HoldsCommand("RescanMovie", "none", 1, "started");
        await MoveAsync(host, Many, "/studio");
        host.Whisparr.Answering = sent =>
        {
            if (older["status"]!.GetValue<string>() != "started"
                || !sent.Is(HttpMethod.Post, "command")
                || !IsReadOfEveryFolder(sent))
            {
                return null;
            }

            older["status"] = "completed";
            return WhisparrDouble.Json(HttpStatusCode.Created, older.ToJsonString());
        };

        await RunAsync(host, "a library sync");

        Assert.Equal(["every folder", "every folder"], Reads(host).Skip(ScenesMovedTogether.MostReadAlone));
        Assert.Equal(Expected(Many, "/studio"), Recorded(host));
    }

    // Whisparr runs a read and an import at the same time, and both would record the file.
    [Theory]
    [InlineData(Many, "every folder")]
    [InlineData(1, "one folder")]
    public async Task AFolderIsReadOnlyOnceTheImportsBeforeItHaveEnded(int moved, string read)
    {
        await using var host = await LinkedAsync(Many);
        await MoveAsync(host, moved, "/studio");
        JsonObject? import = null;
        JsonObject? later = null;
        var wasPending = false;
        host.Whisparr.Answering = sent =>
        {
            wasPending |= sent.Is(HttpMethod.Post, "command") && import is not null
                && host.Whisparr.Commands.Contains(import);
            if (!IsImportListReadAfterTheMoves(host, sent, moved))
            {
                return null;
            }

            if (import is null)
            {
                import = host.Whisparr.HoldsCommand("ManualImport", "files", 1, "queued");
            }
            else if (later is null)
            {
                // Whisparr gets another one meanwhile, and no longer lists a command that the user cancelled.
                later = host.Whisparr.HoldsCommand("ManualImport", "files", 1, "queued");
            }
            else
            {
                host.Whisparr.Commands.Remove(import);
            }

            return null;
        };

        await RunAsync(host, "a library sync");

        Assert.Equal(read, Reads(host).Last());
        Assert.NotNull(later);
        Assert.False(wasPending, "A folder was read beside an import.");
        Assert.Equal(moved, Recorded(host).Count(path => path.Contains("/studio/", StringComparison.Ordinal)));
    }

    // Whisparr can take long over an import, for example while it imports a large download.
    [Fact]
    public async Task AFileIsLinkedOnlyOnceItsFolderWasReadAlsoAfterAnImportThatDoesNotEndInTime()
    {
        await using var host = await LinkedAsync(Many);
        await MoveAsync(host, 4, "/studio");
        var import = host.Whisparr.HoldsCommand("ManualImport", "files", 1, "started");
        var asked = new List<int>();
        host.Whisparr.Answering = sent =>
        {
            if (sent.Method == HttpMethod.Put)
            {
                asked.Add(0);
            }
            else if (sent.Is(HttpMethod.Get, "command"))
            {
                asked[^1]++;
                import["status"] = asked switch
                {
                    // Over when the third scene has its turn, and another one runs at the fourth.
                    [_, _, _] => "completed",
                    [_, _, _, < 5] => "started",
                    [_, _, _, _] => "completed",
                    _ => "started",
                };
            }

            return null;
        };

        await RunAsync(host, "a library sync");

        Assert.Equal([30, 1, 1, 5], asked);
        Assert.Equal(Enumerable.Repeat("one folder", 4), Reads(host));
        Assert.Equal(
            host.Whisparr.Writes.Count(sent => sent.Route == "command"),
            host.Whisparr.Requests.Count(sent => sent.Method == HttpMethod.Get
                && sent.Route.StartsWith("command/", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task NoFolderIsReadWhereTheImportsBeforeItWereNotSeenToEnd()
    {
        await using var host = await LinkedAsync(Many);
        await MoveAsync(host, Many, "/studio");
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "command") ? WhisparrDouble.Lost() : null;

        var said = await RunAsync(host, "a library sync");

        Assert.Contains("Whisparr stopped answering", said, StringComparison.Ordinal);
        Assert.DoesNotContain("every folder", Reads(host));
    }

    // Whisparr can still be reading its folders, and an import beside that gives a scene two records of its file.
    // It can also read them where its answer to the command did not arrive.
    [Theory]
    [InlineData("a link of the studio", false, true)]
    [InlineData("a link of the studio", false, false)]
    [InlineData("a library sync", false, true)]
    [InlineData("a library sync", false, false)]
    [InlineData("a library sync", true, true)]
    [InlineData("a library sync", true, false)]
    [InlineData("a scan", false, true)]
    [InlineData("a scan", false, false)]
    [InlineData("a move in Cove", true, true)]
    [InlineData("a move in Cove", true, false)]
    public async Task NothingIsSentAfterAReadOfEveryFolderThatWasNotSeenToEnd(
        string run, bool isMovedInCove, bool isStartAnswered)
    {
        await using var host = await LinkedAsync(Many);
        host.Whisparr.Knows(Id(70), ExampleLibrary.Studio);
        await (isMovedInCove ? MoveInCoveAsync(host, Many, "/studio") : MoveAsync(host, Many, "/studio"));
        if (run is "a library sync" && isMovedInCove)
        {
            // The job after the move did not reach Whisparr, so the sync is the first to tell it.
            host.Whisparr.Unreachable = true;
            await host.RunJobsAsync();
            host.Whisparr.Unreachable = false;
            await host.HoldSetupAsync();
        }

        await host.AddFileAsync(host.LibraryFolder + "/studio/new.mp4", await host.Library.SceneAsync(Id(70)));
        var isReading = false;
        host.Whisparr.Answering = sent =>
        {
            if (sent.Is(HttpMethod.Post, "command") && IsReadOfEveryFolder(sent))
            {
                isReading = true;
                return isStartAnswered ? null : WhisparrDouble.Lost();
            }

            return isReading && sent.Method == HttpMethod.Get && sent.Route.StartsWith("command/", StringComparison.Ordinal)
                ? WhisparrDouble.Error()
                : null;
        };

        var said = await RunAsync(host, run);

        Assert.Contains("Whisparr stopped answering", said, StringComparison.Ordinal);
        var writes = host.Whisparr.Writes.ToList();
        Assert.True(IsReadOfEveryFolder(writes[^1]), $"{writes[^1]} was sent after the read of every folder.");
    }

    // The sync holds the flag of a scene until its import is over. Sent beside a read of the folders, it can take
    // the file from the scene.
    [Fact]
    public async Task ASyncThatStopsAtTheReadOfEveryFolderSendsNoFlagThatItHeld()
    {
        await using var host = await LinkedAsync(Many);
        host.Whisparr.Knows(Id(70), ExampleLibrary.Studio);
        await host.AddFileAsync(host.LibraryFolder + "/first/new.mp4", await host.Library.SceneAsync(Id(70)));
        await MoveAsync(host, Many, "/studio");
        var isReading = false;
        host.Whisparr.Answering = sent =>
        {
            isReading |= sent.Is(HttpMethod.Post, "command") && IsReadOfEveryFolder(sent);
            return isReading && sent.Method == HttpMethod.Get && sent.Route.StartsWith("command/", StringComparison.Ordinal)
                ? WhisparrDouble.Error()
                : null;
        };

        var ran = await host.SyncLibraryAsync(alsoMonitor: true);

        Assert.Contains("Whisparr stopped answering", ran.Summaries[^1], StringComparison.Ordinal);
        var writes = host.Whisparr.Writes.ToList();
        Assert.Contains("ManualImport", Commands(host));
        Assert.True(IsReadOfEveryFolder(writes[^1]), $"{writes[^1]} was sent after the read of every folder.");
    }

    // Nobody pressed it, and the job after the next scan goes on.
    [Fact]
    public async Task TheJobAfterAScanEndsWithWorkLeftWhereWhisparrStopsAnswering()
    {
        await using var host = await LinkedAsync(Many);
        await MoveAsync(host, Many, "/studio");
        host.Whisparr.Answering = sent =>
            sent.Is(HttpMethod.Post, "command") && IsReadOfEveryFolder(sent) ? WhisparrDouble.Lost() : null;

        await host.EndLibraryScanAsync();
        var ran = await host.RunJobsAsync();

        Assert.Equal(JobStatus.Completed, host.LastJob.Status);
        Assert.Equal(JobUnitOutcome.Failed, ran.Units[^1].Outcome);
    }

    [Theory]
    [InlineData("a link of the studio")]
    [InlineData("a library sync")]
    [InlineData("a move in Cove")]
    public async Task TheJobSaysThatItWaitsForWhisparr(string run)
    {
        await using var host = await LinkedAsync(Many);
        await (run is "a move in Cove" ? MoveInCoveAsync(host, Many, "/studio") : MoveAsync(host, Many, "/studio"));

        var progress = run switch
        {
            "a link of the studio" => await host.LinkEntityAsync(),
            "a library sync" => await host.SyncLibraryAsync(),
            _ => await host.RunJobsAsync(),
        };

        string[] said =
            [ScenesMovedTogether.Moving, ScenesMovedTogether.Reading, ScenesMovedTogether.Linking];
        Assert.Equal(said, progress.Reports.Select(report => report.SubTask).Intersect(said));
    }

    [Fact]
    public async Task FewScenesAreEachReadAlone()
    {
        const int few = ScenesMovedTogether.MostReadAlone;
        await using var host = await LinkedAsync(few);
        await MoveAsync(host, few, "/studio");

        await RunAsync(host, "a library sync");

        Assert.Equal(Enumerable.Repeat("one folder", few), Reads(host));
        Assert.Equal(Expected(few, "/studio"), Recorded(host));
    }

    // Whisparr would go on with the old name in the new folder, and take the file of the other video.
    [Fact]
    public async Task ASceneIsNotMovedToAFolderWhereAnotherVideoHasTheNameOfItsFile()
    {
        await using var host = await LinkedAsync(Many);
        await MoveAsync(host, Many, "/studio");
        await host.AddFileAsync(host.LibraryFolder + "/studio/" + Before(Many), await host.Library.SceneAsync(Id(99)));
        var last = host.Whisparr.SceneRow(Id(Many));
        var recordedWhenMoved = new List<int>();
        host.Whisparr.Arriving = sent =>
        {
            if (sent.ToString() == $"PUT movie/{last["id"]}"
                && sent.Json!["path"]!.GetValue<string>() == WhisparrDouble.RootFolder + "/studio")
            {
                recordedWhenMoved.Add(host.Whisparr.SceneFiles.Count(file =>
                    file["movieId"]!.GetValue<int>() == last["id"]!.GetValue<int>()));
            }

            return Task.CompletedTask;
        };

        await RunAsync(host, "a library sync");

        Assert.Equal([0], recordedWhenMoved);
        Assert.Equal(Expected(Many, "/studio"), Recorded(host));
        Assert.True(File.Exists(host.LibraryFolder + "/studio/" + Before(Many)));
    }

    // Whisparr would drop the records of the files that it was not told of yet.
    [Fact]
    public async Task AStoppedRunLeavesTheRestToTheNextOne()
    {
        await using var host = await LinkedAsync(Many);
        await MoveAsync(host, Many, "/studio");
        using var stopping = new CancellationTokenSource();
        var moves = 0;
        host.Whisparr.Arriving = sent => sent.Method == HttpMethod.Put
            && ++moves == ScenesMovedTogether.MostReadAlone + 2
                ? stopping.CancelAsync()
                : Task.CompletedTask;

        await host.SyncLibraryAsync(stopping: stopping);

        Assert.Equal(JobStatus.Cancelled, host.LastJob.Status);
        Assert.DoesNotContain("every folder", Reads(host));
        Assert.Equal(Many, host.Whisparr.SceneFiles.Count);

        host.Whisparr.Arriving = _ => Task.CompletedTask;
        await RunAsync(host, "a library sync");

        Assert.DoesNotContain("ManualImport", Commands(host));
        Assert.Equal(Expected(Many, "/studio"), Recorded(host));
    }

    // The file of a scene that Whisparr was not told of would lose its record.
    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "refused by Whisparr")]
    [InlineData(HttpStatusCode.InternalServerError, "not confirmed by Whisparr")]
    public async Task ScenesAreReadAloneWhereWhisparrDoesNotMoveOne(HttpStatusCode status, string counted)
    {
        await using var host = await LinkedAsync(Many);
        await MoveAsync(host, Many, "/studio");
        var last = $"PUT movie/{host.Whisparr.SceneRow(Id(Many))["id"]}";
        host.Whisparr.Answering = sent => sent.ToString() == last ? WhisparrDouble.Json(status, "[]") : null;

        Assert.Equal($"{Many - 1} files linked, 1 scene {counted}.", await RunAsync(host, "a link of the studio"));

        Assert.DoesNotContain("every folder", Reads(host));
        Assert.Equal(Many, host.Whisparr.SceneFiles.Count);
    }

    // The old scene keeps the file until the drive is back, and Whisparr would download it again.
    [Fact]
    public async Task ScenesAreReadAloneWhileTheFileOfAnOldSceneIsAway()
    {
        await using var host = await LinkedAsync(Many);
        var other = await AlsoLinkedAsync(host);
        host.Whisparr.Holds(host.Whisparr.Knows(Id(99), ExampleLibrary.Studio), monitored: false);
        await MoveAsync(host, Many, "/studio");
        await StartLinkAsync(host);
        File.Delete(host.LibraryFolder + "/owned/other.mp4");
        await using (var db = host.NewContext())
        {
            await db.Set<VideoRemoteId>().Where(id => id.VideoId == other)
                .ExecuteUpdateAsync(id => id.SetProperty(row => row.RemoteId, Id(99)), Ct);
        }

        await host.RunJobsAsync();

        Assert.DoesNotContain("every folder", Reads(host));
        Assert.True(host.Whisparr.SceneRow(Id(50))["hasFile"]!.GetValue<bool>());
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Id(int number)
        => string.Create(CultureInfo.InvariantCulture, $"44444444-4444-4444-8444-{number:D12}");

    private static string Before(int number) => $"before-{number}.mp4";

    private static bool IsImportListReadAfterTheMoves(WhisparrSyncHost host, SentRequest sent, int moves)
        => sent.Is(HttpMethod.Get, "command")
            && host.Whisparr.Writes.Count(write => write.Method == HttpMethod.Put) == moves;

    private static string After(int number) => $"after-{number}.mp4";

    private static async Task<WhisparrSyncHost> LinkedAsync(int scenes)
    {
        var host = await WhisparrSyncHost.StartAsync(clock: new WaitingClock());
        var library = await host.FinishSetupAsync();
        var studio = await host.Library.StudioAsync(ExampleLibrary.Studio);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio, monitored: false);
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with
        {
            LinkAfterScan = LinkAfterScanMark.TurnedOnAt(DateTime.UtcNow.AddDays(-1)),
            PerformersInWhisparr = PerformersInWhisparr.HiddenByWhisparr,
        });
        for (var number = 1; number <= scenes; number++)
        {
            host.Whisparr.Holds(host.Whisparr.Knows(Id(number), ExampleLibrary.Studio), monitored: false);
            await host.AddFileAsync($"{library}/owned/{Before(number)}", await host.Library.SceneAsync(Id(number), studio));
        }

        await host.HoldSetupAsync();
        Assert.Equal($"{scenes} files linked.", await RunAsync(host, "a link of the studio"));
        host.Whisparr.FinishRefreshes();
        host.Whisparr.Forget();
        return host;
    }

    private static async Task MoveAsync(WhisparrSyncHost host, int scenes, string folder)
    {
        Directory.CreateDirectory(host.LibraryFolder + folder);
        for (var number = 1; number <= scenes; number++)
        {
            var from = $"{host.LibraryFolder}/owned/{Before(number)}";
            var to = $"{host.LibraryFolder}{folder}/{After(number)}";
            File.Move(from, to);
            await host.Library.ForgetFileAsync(from);
            await host.Library.FileAsync(to, videoId: number, new FileInfo(to).Length);
        }
    }

    private static async Task MoveInCoveAsync(WhisparrSyncHost host, int scenes, string folder)
    {
        for (var number = 1; number <= scenes; number++)
        {
            await host.MoveInCoveAsync(number, $"{host.LibraryFolder}{folder}/{After(number)}");
        }
    }

    // A scene of no studio.
    private static async Task<int> AlsoLinkedAsync(WhisparrSyncHost host, string file = "/owned/other.mp4")
    {
        host.Whisparr.Holds(host.Whisparr.Knows(Id(50)), monitored: false);
        var video = await host.Library.SceneAsync(Id(50));
        await host.AddFileAsync(host.LibraryFolder + file, video);
        await RunAsync(host, "a library sync");
        host.Whisparr.FinishRefreshes();
        host.Whisparr.Forget();
        return video;
    }

    private static async Task StartLinkAsync(WhisparrSyncHost host)
        => Assert.NotNull((await host.PostAsync<LinkFilesEnqueued>("entity/studio/1/link-files")).JobId);

    private static async Task<string> RunAsync(WhisparrSyncHost host, string run)
    {
        switch (run)
        {
            case "a link of the studio":
                return (await host.LinkEntityAsync()).Summaries[^1];
            case "a library sync":
                return (await host.SyncLibraryAsync()).Summaries[^1];
            case "a move in Cove":
                return (await host.RunJobsAsync()).Summaries[^1];
            default:
                await host.EndLibraryScanAsync();
                return (await host.RunJobsAsync()).Summaries[^1];
        }
    }

    private static IEnumerable<string> Expected(int scenes, string folder)
        => Enumerable.Range(1, scenes).Select(number => $"{WhisparrDouble.RootFolder}{folder}/{After(number)}")
            .Order(StringComparer.Ordinal);

    private static IEnumerable<string> Recorded(WhisparrSyncHost host)
        => host.Whisparr.SceneFiles.Select(file => file["path"]!.GetValue<string>()).Order(StringComparer.Ordinal);

    private static IEnumerable<string> Commands(WhisparrSyncHost host)
        => host.Whisparr.Writes.Where(sent => sent.Route == "command")
            .Select(sent => sent.Json!["name"]!.GetValue<string>());

    private static IEnumerable<string> Reads(WhisparrSyncHost host)
        => host.Whisparr.Writes
            .Where(sent => sent.Route == "command" && sent.Json!["name"]!.GetValue<string>() == "RescanMovie")
            .Select(sent => IsReadOfEveryFolder(sent) ? "every folder" : "one folder");

    private static bool IsReadOfEveryFolder(SentRequest sent)
        => sent.Json!["name"]!.GetValue<string>() == "RescanMovie" && sent.Json["movieId"] is null;
}
