using System.Globalization;
using System.Net;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

// "Link my files" for one studio or performer: the press, which scenes its job reads, what it waits for
// and why it links nothing. HandOverTests says what it does with a scene Whisparr holds.
public sealed class LinkEntityFilesTests
{
    private const string NotReady =
        "Whisparr Sync setup is not finished. The Import webhook check failed. Finish the setup in "
            + "Settings → Extensions → Whisparr Sync.";

    private const string SourceNotRead = "Cove could not read which metadata source Whisparr uses.";

    // Cove's job list shows only the description, so the job carries the name. The press reads neither a
    // scene nor what an add would name, so it does not grow with the studio.
    [Theory]
    [InlineData("studio", "reflect-owned", HttpStatusCode.Accepted, "[Whisparr Sync] Link my files, Studio 1")]
    [InlineData("performer", "reflect-owned", HttpStatusCode.Accepted, "[Whisparr Sync] Link my files, Performer 2")]
    [InlineData("studio", "monitor", HttpStatusCode.OK, "[Whisparr Sync] Link my files, Studio 1")]
    public async Task APressStartsOneJobNamedForTheEntityAndReadsNoScene(
        string kind, string verb, HttpStatusCode status, string named)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);

        using var answered = await host.PostRawAsync($"entity/{kind}/1/{verb}");

        Assert.Equal(status, answered.StatusCode);
        Assert.Equal(named, Assert.Single(host.Jobs.Enqueued).Description);
        string[] late = ["movie", "moviefile", "manualimport", "rootfolder", "qualityprofile"];
        Assert.DoesNotContain(host.Whisparr.Requests, sent => late.Contains(sent.Route));
    }

    // The setup can stop passing between the press and the job.
    [Theory]
    [InlineData(false, "No files were linked. ")]
    [InlineData(true, "No files were linked and the older scenes were not monitored. ")]
    public async Task AJobWhoseSetupIsNotCompleteWhenItStartsSendsNothingAndFailsSayingWhy(
        bool allScenes, string nothingDone)
    {
        await using var host = await PressedAsync(allScenes);
        host.Whisparr.Notifications.Clear();

        var progress = await host.RunJobsAsync();

        Assert.Equal(nothingDone + NotReady, progress.Summaries[^1]);
        AssertFailed(host, nothingDone + NotReady);
        Assert.Empty(host.Whisparr.Writes);
    }

    // The setup check still reads the source, and the read after it does not.
    [Theory]
    [InlineData(false, "No files were linked. ")]
    [InlineData(true, "No files were linked and the older scenes were not monitored. ")]
    public async Task AJobThatCannotReadTheMetadataSourceFailsSayingWhatItDidNotDo(
        bool allScenes, string nothingDone)
    {
        await using var host = await PressedAsync(allScenes, locked: false);
        OnlyTheSetupCheckReads(host, "config/metadatasource", "{}");

        await host.RunJobsAsync();

        AssertFailed(host, nothingDone + SourceNotRead);
        Assert.Empty(host.Whisparr.Writes);
    }

    // An import between two root folders copies the file in full, and the job cannot tell without them.
    // The setup check read them, and Cove holds that for five minutes. Here a slow Whisparr takes that long.
    [Fact]
    public async Task AJobThatCannotReadTheRootFoldersLinksNothingAndSaysWhy()
    {
        var clock = new MovableClock(DateTimeOffset.UtcNow);
        await using var host = await WhisparrSyncHost.StartAsync(clock: clock);
        await FillAsync(host);
        OnlyTheSetupCheckReads(host, "rootfolder", "{}");
        host.Whisparr.Arriving = sent =>
        {
            clock.Advance(sent.Is(HttpMethod.Get, "config/host") ? TimeSpan.FromMinutes(5) : TimeSpan.Zero);
            return Task.CompletedTask;
        };

        var progress = await host.LinkEntityAsync();

        Assert.Equal(
            "No files were linked: Whisparr has no root folder, so Cove could not check whether an import would "
                + "copy the data.",
            progress.Summaries[^1]);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AJobThatCouldNotMonitorTheOlderScenesReportsWorkLeftUndone(bool notRead)
    {
        await using var host = await PressedAsync(allScenes: true);
        host.Whisparr.Scenes[1]["monitored"] = false;
        host.Whisparr.Answering = sent => (sent.Method.Method, notRead) switch
        {
            ("GET", true) when sent.Route.EndsWith("/works", StringComparison.Ordinal) => WhisparrDouble.TooLong(),
            ("PATCH", false) => WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]"),
            _ => null,
        };

        var progress = await host.RunJobsAsync();

        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.False(host.Whisparr.Scenes[1]["monitored"]!.GetValue<bool>());
    }

    // More scenes than one page of the walk. The scene of another studio is in the same folder.
    [Fact]
    public async Task EverySceneOfTheStudioIsReadOnceAndNoOtherScene()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        var expected = new List<string> { ExampleLibrary.OwnedScene };
        for (var number = 0; number < 100; number++)
        {
            expected.Add(await AddSceneAsync(host, number));
        }

        await host.Library.FileAsync(
            host.LibraryFolder + "/many/other studio.mp4",
            await host.Library.SceneAsync(ExampleLibrary.OtherScene, await host.Library.StudioAsync()),
            size: 41);

        await host.LinkEntityAsync();

        Assert.Equal(expected.Order(), ScenesRead(host).Order());
    }

    [Fact]
    public async Task AJobStopsReadingOnceWhisparrStopsAnsweringAndFailsSayingWhy()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        for (var number = 0; number < 4; number++)
        {
            await AddSceneAsync(host, number);
        }

        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "movie");

        var progress = await host.LinkEntityAsync();

        Assert.Equal(3, ScenesRead(host).Distinct().Count());
        AssertFailed(
            host,
            "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run this again.");
        Assert.EndsWith(
            ", then Whisparr stopped answering. Check that Whisparr is running.",
            progress.Summaries[^1],
            StringComparison.Ordinal);
    }

    // The folder is there, and Whisparr sees no file at any path Cove can ask it about.
    [Fact]
    public async Task ALibraryFolderWhisparrDoesNotSeeHandsNothingOverAndIsNamed()
    {
        await using var host = await StudioAsync();
        var folder = host.AddLibraryFolder("/not/a/root/folder");
        await host.AddFileAsync(folder + "/unseen/unseen.mp4", videoId: 1);

        var said = (await host.LinkEntityAsync()).Summaries[^1];

        Assert.StartsWith(
            $"1 folder created, 1 file linked, 0 imported by Whisparr. Nothing under {folder} was linked: "
                + "Whisparr has no file of the right size at ",
            said,
            StringComparison.Ordinal);
        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal(
            folder, Assert.Single((await host.StoredOptionsAsync()).InstanceSettings.OutboundRefusals).Root);
        Assert.Contains(
            host.Log.Lines,
            line => line.Message.Contains(
                "Studio ended: 1 linked, 0 recorded by Whisparr, 0 not recorded, 0 scenes with no Whisparr entry",
                StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/elsewhere", true, "Nothing was linked: These folders are not in a Cove library path.")]
    [InlineData("/elsewhere", false, "Some files were not linked. Their videos have no ID from the metadata source Whisparr uses.")]
    [InlineData(null, true, "0 imported by Whisparr.")]
    public async Task AStudioWithNothingToLinkEndsSayingWhy(string? folder, bool withAnId, string said)
    {
        await using var host = await StudioAsync(withAnId);
        if (folder is not null)
        {
            await host.Library.FileAsync(folder + "/scene.mp4", videoId: 1, size: 41);
        }

        Assert.Equal(said, (await host.LinkEntityAsync()).Summaries[^1]);
        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr makes the scenes of a studio while it reads the studio's scene list, so a scene looked
    // up before that read ends is not there yet.
    [Fact]
    public async Task TheJobWaitsForWhisparrToFinishReadingTheScenesOfTheStudio()
    {
        await using var host = await WhisparrSyncHost.StartAsync(clock: new WakesAtOnce());
        await FillAsync(host);
        await host.PressEntityAsync("monitor");
        var reading = Assert.Single(host.Whisparr.Commands, command => command["name"]!.GetValue<string>() == "RefreshStudios");
        reading["status"] = "started";
        host.Whisparr.Forget();
        host.Whisparr.Answering = sent =>
        {
            if (sent.Is(HttpMethod.Get, "command") && Asked(host, "command") > 1)
            {
                reading["status"] = "completed";
            }

            return null;
        };

        var progress = await host.RunJobsAsync();

        var asked = host.Whisparr.Requests.Select(sent => sent.ToString()).ToList();
        Assert.Equal(2, Asked(host, "command"));
        Assert.InRange(asked.LastIndexOf("GET command"), 0, asked.IndexOf("GET movie"));
        Assert.Equal(
            (0d, "Waiting for Whisparr to finish reading this studio's scene list."), progress.Reports[0]);
        Assert.Single(host.Whisparr.SceneFiles);
    }

    [Fact]
    public async Task WhereTheCommandsOfWhisparrAreNotReadTheJobDoesNotWait()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "command")
            ? WhisparrDouble.Error()
            : null;

        await host.LinkEntityAsync();

        Assert.Equal(1, Asked(host, "command"));
        Assert.Single(host.Whisparr.SceneFiles);
    }

    [Fact]
    public async Task ForAStudioWhisparrDoesNotHaveThereIsNoReadToWaitFor()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);

        await host.LinkEntityAsync();

        Assert.Equal(0, Asked(host, "command"));
        Assert.Equal([ExampleLibrary.OwnedScene], ScenesRead(host));
    }

    // The job is queued and has not started.
    private static async Task<WhisparrSyncHost> PressedAsync(bool allScenes, bool locked = true)
    {
        var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.MetadataSource["locked"] = locked;
        await host.HoldSetupAsync();
        if (allScenes)
        {
            await host.PressEntityAsync("scope", new { scope = "allScenes" });
        }
        else
        {
            await host.PostAsync<ReflectOwnedEnqueued>("entity/studio/1/reflect-owned");
        }

        host.Whisparr.Forget();
        return host;
    }

    private static async Task<WhisparrSyncHost> StudioAsync(bool withAnId = true)
    {
        var host = await WhisparrSyncHost.StartAsync();
        await FillAsync(host, withAnId, withAFile: false);
        return host;
    }

    // A studio with one scene, which Whisparr holds.
    private static async Task FillAsync(WhisparrSyncHost host, bool withAnId = true, bool withAFile = true)
    {
        await host.FinishSetupAsync();
        var scene = await host.Library.SceneAsync(
            withAnId ? ExampleLibrary.OwnedScene : null, await host.Library.StudioAsync(ExampleLibrary.Studio));
        if (withAFile)
        {
            await host.AddFileAsync(host.LibraryFolder + "/owned/scene.mp4", scene);
        }

        host.Whisparr.HoldsStudio(ExampleLibrary.Studio, monitored: false);
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio));
        await host.HoldSetupAsync();
    }

    private static async Task<string> AddSceneAsync(WhisparrSyncHost host, int number)
    {
        var foreignId = string.Create(CultureInfo.InvariantCulture, $"00000000-0000-4000-8000-{number:D12}");
        await host.Library.FileAsync(
            host.LibraryFolder + $"/many/{number}.mp4", await host.Library.SceneAsync(foreignId, studioId: 1), size: 41);
        return foreignId;
    }

    private static void OnlyTheSetupCheckReads(WhisparrSyncHost host, string route, string then)
        => host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, route) && Asked(host, route) > 1
            ? WhisparrDouble.Json(HttpStatusCode.OK, then)
            : null;

    private static int Asked(WhisparrSyncHost host, string route)
        => host.Whisparr.Requests.Count(sent => sent.Is(HttpMethod.Get, route));

    private static IEnumerable<string> ScenesRead(WhisparrSyncHost host)
        => host.Whisparr.Requests.Where(sent => sent.Is(HttpMethod.Get, "movie"))
            .Select(sent => sent.Query("stashId")!);

    private static void AssertFailed(WhisparrSyncHost host, string said)
        => Assert.Equal(
            (JobStatus.Failed, said), (host.Jobs.GetAllJobs()[^1].Status, host.Jobs.GetAllJobs()[^1].Error));
}
