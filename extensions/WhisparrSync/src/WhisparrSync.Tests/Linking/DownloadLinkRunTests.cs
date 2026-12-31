using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

// Each download comes in through the webhook, and the worker starts the job.
public sealed class DownloadLinkRunTests
{
    private const string Root = WhisparrDouble.RootFolder;

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);

    // Whisparr loses a file that Renamer moves out of the folder it records, so the link comes first.
    // The scan reads the names when it starts, so it comes last.
    [Fact]
    public async Task OneJobLinksTheNewDownloadsThenHasThemRenamedAndThenLeavesThemToTheScan()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var links = 0;
        host.Renamer.Handling = async () =>
        {
            links = WhisparrSyncHost.LinksIn(host.LibraryFolder).Count;
            var scene = host.Renamer.Events[^1].EntityId;
            var file = (await host.FilesAsync()).Single(held => held.VideoId == scene).Path;
            File.Move(file, file.Replace("scene", "A Title ", StringComparison.Ordinal));
            await host.Library.ChangeAsync<VideoFile>(
                (await host.Library.FileAtAsync(file))!.Value,
                row => row.Basename = row.Basename.Replace("scene", "A Title ", StringComparison.Ordinal));
            await worker.WakeAsync();
            Assert.Empty(host.Scans.Started);
        };
        await DeliverAsync(host, 0);
        await DeliverAsync(host, 1);

        await worker.WakeAsync();
        await worker.WakeAsync();
        var job = Assert.Single(host.Jobs.Enqueued);
        Assert.Equal(("[Whisparr Sync] Link new downloads", true), (job.Description, job.Exclusive));

        await host.RunJobsAsync();
        Assert.Equal(2, links);
        Assert.Equal(WhisparrSyncHost.LinksIn(host.LibraryFolder), Recorded(host));
        Assert.Equal(await ScenesAsync(host), host.Renamer.Events.Select(raised => raised.EntityId));

        await worker.WakeAsync();
        Assert.Equal([PathOf(host, "A Title 000"), PathOf(host, "A Title 001")], Scanned(host, 0));
    }

    // As many files as one job takes would start a scan on their own.
    [Fact]
    public async Task AJobTakesAHundredDownloadsAndTheNextTheRest()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        for (var n = 0; n <= DownloadsToLink.BatchCeiling; n++)
        {
            await DeliverAsync(host, n);
        }

        await LinkAsync(host, worker);
        Assert.Equal(DownloadsToLink.BatchCeiling, WhisparrSyncHost.LinksIn(host.LibraryFolder).Count);
        Assert.Empty(host.Scans.Started);

        await LinkAsync(host, worker);
        Assert.Equal(DownloadsToLink.BatchCeiling + 1, WhisparrSyncHost.LinksIn(host.LibraryFolder).Count);
        await worker.WakeAsync();
        Assert.Equal(2, host.Jobs.Enqueued.Count);
        Assert.Equal([DownloadsToLink.BatchCeiling, 1], host.Scans.Started.Select(scan => scan!.Paths!.Count));
    }

    // Cove raised an update itself for a new file of a scene that has details. Renamer names a file from
    // the details, so an update before them renames nothing.
    [Fact]
    public async Task RenamerIsToldOnlyOfALinkedSceneThatHasDetailsAndHadNoUpdate()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await host.Library.SceneAsync(SceneId(1));
        var merging = host.Metadata.Merging;
        host.Metadata.Merging = video =>
            host.Metadata.Merged[^1].RemoteId == SceneId(2) ? Task.FromResult(false) : merging(video);
        for (var n = 0; n < 3; n++)
        {
            await DeliverAsync(host, n);
        }

        await LinkAsync(host, worker);

        Assert.Equal(3, WhisparrSyncHost.LinksIn(host.LibraryFolder).Count);
        Assert.Equal([await SceneOfAsync(host, 0)], host.Renamer.Events.Select(raised => raised.EntityId));
    }

    [Theory]
    [InlineData("\"Director\" IS NULL", 1)]
    [InlineData("UPDATE \"whisparrsync_files_to_research\"", 2)]
    public async Task ADatabaseFailureOverOneLinkedDownloadLeavesTheOthersAsTheyWere(string query, int renamed)
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await DeliverAsync(host, 0);
        await DeliverAsync(host, 1);
        await worker.WakeAsync();

        var failed = false;
        using (new WatchedQueries(host, query, () =>
        {
            failed = true;
            throw new InvalidOperationException("The database gave no answer.");
        }))
        {
            await host.RunJobsAsync();
        }

        Assert.True(failed);
        Assert.Equal(JobStatus.Completed, Assert.Single(host.Jobs.GetAllJobs()).Status);
        Assert.Equal(renamed, host.Renamer.Events.Count);
        await worker.WakeAsync();
        Assert.Equal([PathOf(host, "scene000"), PathOf(host, "scene001")], Scanned(host, 0));
    }

    // Nothing is sent to Whisparr meanwhile, and nothing says when the check will pass. The files need
    // their previews before that. A check that is known to fail starts no job, because one for each wake
    // would fill Cove's job list.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhileASetupCheckFailsDownloadsAreScannedAndAPassThatFindsItReadyHasThemLinked(bool known)
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        host.Whisparr.MediaManagement["copyUsingHardlinks"] = false;
        if (known)
        {
            Assert.False((await host.GetAsync<SetupCheckView>("setup")).Ready);
        }

        await DeliverAsync(host, 0);
        host.Whisparr.Forget();
        await worker.WakeAsync();
        var progress = await host.RunJobsAsync();
        var jobs = known ? 0 : 1;
        Assert.Equal(jobs, host.Jobs.Enqueued.Count);
        Assert.Equal(jobs, progress.Units.Count(unit => unit.Outcome is JobUnitOutcome.Failed));

        await worker.WakeAsync();
        Assert.Equal([PathOf(host, "scene000")], Scanned(host, 0));
        await DeliverAsync(host, 1);
        await worker.WakeAsync();
        Assert.Equal([PathOf(host, "scene001")], Scanned(host, 1));

        await worker.PassAsync();
        await worker.WakeAsync();
        Assert.Equal(jobs, host.Jobs.Enqueued.Count);
        Assert.Empty(WhisparrSyncHost.LinksIn(host.LibraryFolder));
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Route.StartsWith("movie", StringComparison.Ordinal));

        host.Whisparr.MediaManagement["copyUsingHardlinks"] = true;
        await worker.PassAsync();
        await LinkAsync(host, worker);
        Assert.Equal(jobs + 1, host.Jobs.Enqueued.Count);
        Assert.Equal(WhisparrSyncHost.LinksIn(host.LibraryFolder), Recorded(host));
        Assert.Equal(await ScenesAsync(host), host.Renamer.Events.Select(raised => raised.EntityId));
    }

    // Several requests in a row with no answer end the job before it reaches the last downloads.
    [Theory]
    [InlineData(2, JobStatus.Completed)]
    [InlineData(5, JobStatus.Failed)]
    public async Task DownloadsWhisparrGaveNoAnswerAboutAreLinkedByALaterJob(int downloads, JobStatus ended)
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        for (var n = 0; n < downloads; n++)
        {
            await DeliverAsync(host, n);
        }

        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "movie");
        await LinkAsync(host, worker);
        Assert.Equal(ended, Assert.Single(host.Jobs.GetAllJobs()).Status);
        Assert.Empty(host.Renamer.Events);

        host.Whisparr.Answering = null;
        await worker.PassAsync();
        await LinkAsync(host, worker);
        Assert.Equal(downloads, WhisparrSyncHost.LinksIn(host.LibraryFolder).Count);
        Assert.Equal(await ScenesAsync(host), host.Renamer.Events.Select(raised => raised.EntityId));
    }

    [Fact]
    public async Task ADownloadThatWaitsForItsLinkIsLinkedAfterARestart()
    {
        await using var host = await StartAsync();
        await using (await RunningWorker.StartWithAPassAsync(host))
        {
            await DeliverAsync(host, 0);
        }

        // Without its record, the reading of the history does not bring the file back.
        host.Whisparr.History.Clear();
        await host.RestartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);

        await LinkAsync(host, worker);
        await worker.WakeAsync();

        Assert.Single(WhisparrSyncHost.LinksIn(host.LibraryFolder));
        Assert.Single(host.Renamer.Events);
        Assert.Equal([PathOf(host, "scene000")], Scanned(host, 0));
    }

    // A scene that Whisparr always fails on would start a job for ever.
    [Fact]
    public async Task ADownloadWhisparrNeverAnswersAboutIsGivenUpAfterThreeJobs()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await DeliverAsync(host, 0);
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "movie");

        for (var pass = 0; pass < DownloadsToLink.UnansweredCeiling + 2; pass++)
        {
            await LinkAsync(host, worker);
            await worker.PassAsync();
        }

        Assert.Equal(DownloadsToLink.UnansweredCeiling, host.Jobs.Enqueued.Count);
        Assert.Contains([PathOf(host, "scene000")], host.Scans.Started.Select(scan => scan!.Paths));
    }

    // Whisparr would lose the file if Renamer moved it now. It still needs its previews.
    [Fact]
    public async Task ADownloadWhoseSceneWhisparrNoLongerHasIsScannedAndNotRenamed()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await DeliverAsync(host, 0);
        host.Whisparr.Scenes.Clear();

        await LinkAsync(host, worker);
        await worker.WakeAsync();

        Assert.Empty(WhisparrSyncHost.LinksIn(host.LibraryFolder));
        Assert.Empty(host.Renamer.Events);
        Assert.Equal([PathOf(host, "scene000")], Scanned(host, 0));
    }

    // Cove runs no part of a job that is cancelled before it starts, so another takes its
    // downloads. One that the user stops while it runs is not started again.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACancelledJobIsStartedAgainOnlyWhereItHadNotStarted(bool running)
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await DeliverAsync(host, 0);
        await worker.WakeAsync();
        if (running)
        {
            using var stopping = new CancellationTokenSource();
            host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Get, "movie") ? stopping.CancelAsync() : Task.CompletedTask;
            await host.RunJobsAsync(stopping);
            host.Whisparr.Arriving = _ => Task.CompletedTask;
            Assert.Equal(JobStatus.Cancelled, Assert.Single(host.Jobs.GetAllJobs()).Status);
        }
        else
        {
            Assert.True(host.Jobs.Cancel(Assert.Single(host.Jobs.GetAllJobs()).Id));
        }

        await worker.PassAsync();
        await LinkAsync(host, worker);

        Assert.Equal(running ? 1 : 2, host.Jobs.Enqueued.Count);
        Assert.Equal(running ? 0 : 1, host.Renamer.Events.Count);
        await worker.WakeAsync();
        Assert.Equal([PathOf(host, "scene000")], Scanned(host, 0));
    }

    [Fact]
    public async Task DownloadsLeftWhenRenamerIsTurnedOffAreScannedAndNotLinked()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await DeliverAsync(host, 0);
        await host.Renamer.DisableAsync();

        await worker.WakeAsync();
        await worker.WakeAsync();
        await host.Renamer.EnableAsync();
        await worker.WakeAsync();

        Assert.Empty(host.Jobs.Enqueued);
        Assert.Equal([PathOf(host, "scene000")], Scanned(host, 0));
    }

    // Whisparr records one file for a scene, the one it was given last. An older file given to it in
    // place of the download leaves the download under the library's own name.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyTheDownloadIsGivenToWhisparrWhereItsSceneHasAnOlderFile(bool onAnotherDrive)
    {
        await using var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(Now));
        host.Renamer.Install();
        var archive = onAnotherDrive ? host.AddLibraryFolder("/archive") : null;
        if (onAnotherDrive)
        {
            host.Whisparr.HoldsRootFolder("/archive");
            await host.AddFileAsync(archive + "/held/other.mp4");
        }

        var folder = await host.FinishSetupAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var scene = await host.Library.UntitledSceneAsync(SceneId(0));
        await host.AddFileAsync((archive ?? folder) + "/older/older.mp4", scene);
        await DeliverAsync(host, 0);
        host.Whisparr.Forget();

        await LinkAsync(host, worker);

        var link = Assert.Single(WhisparrSyncHost.LinksIn(folder));
        Assert.True(WhisparrSyncHost.IsOneFile(link, folder + Below(0)));
        Assert.Equal([Root + link[folder.Length..]], Attached(host));
        Assert.Equal(scene, Assert.Single(host.Renamer.Events).EntityId);
    }

    // The webhook can report the earlier one again after the later one arrived.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OfTwoDownloadsOfOneSceneTheLaterIsGivenToWhisparrAndBothAreScanned(bool earlierReportedAgain)
    {
        await using var host = await StartAsync();
        var folder = host.LibraryFolder;
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var earlier = await DeliverAsync(host, 0);
        await DeliverAsync(host, 1, scene: 0);
        if (earlierReportedAgain)
        {
            await host.DeliverTakenAsync(earlier);
        }

        host.Whisparr.Forget();
        await LinkAsync(host, worker);
        await worker.WakeAsync();

        var link = Assert.Single(WhisparrSyncHost.LinksIn(folder));
        Assert.True(WhisparrSyncHost.IsOneFile(link, folder + Below(1)));
        Assert.Equal([Root + link[folder.Length..]], Attached(host));
        Assert.Single(host.Renamer.Events);
        Assert.Equal(
            [PathOf(host, "scene000"), PathOf(host, "scene001")],
            host.Scans.Started.SelectMany(scan => scan!.Paths!).Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AnOlderFileThatIsAlreadyLinkedIsNotGivenToWhisparrAgain()
    {
        await using var host = await StartAsync();
        var folder = host.LibraryFolder;
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        await DeliverAsync(host, 0);
        await LinkAsync(host, worker);
        await DeliverAsync(host, 1, scene: 0);
        host.Whisparr.Forget();

        await LinkAsync(host, worker);

        var link = Assert.Single(
            WhisparrSyncHost.LinksIn(folder), link => WhisparrSyncHost.IsOneFile(link, folder + Below(1)));
        Assert.Equal([Root + link[folder.Length..]], Attached(host));
    }

    // The link is made before Whisparr is asked to use its folder. It is on disk where Whisparr refused,
    // and Whisparr still records the library's own name.
    [Fact]
    public async Task ALinkWhisparrDidNotTakeDoesNotHaveTheFileRenamed()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var delivery = await DeliverAsync(host, 0);
        host.Whisparr.Answering = sent =>
            sent.Method == HttpMethod.Put && sent.Route.StartsWith("movie/", StringComparison.Ordinal)
                ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
                : null;

        await LinkAsync(host, worker);
        await host.DeliverTakenAsync(delivery);
        await LinkAsync(host, worker);

        Assert.Equal(2, host.Jobs.Enqueued.Count);
        Assert.Single(WhisparrSyncHost.LinksIn(host.LibraryFolder));
        Assert.Empty(Attached(host));
        Assert.Empty(host.Renamer.Events);
    }

    // The webhook reports a download again whose link is on disk.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALinkedDownloadIsRenamedWithNothingSentOnlyWhereWhisparrRecordsItsLink(bool recorded)
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var delivery = await DeliverAsync(host, 0);
        await LinkAsync(host, worker);
        if (!recorded)
        {
            await DeliverAsync(host, 1, scene: 0);
            await LinkAsync(host, worker);
        }

        host.Renamer.Events.Clear();
        host.Whisparr.Forget();
        await host.DeliverTakenAsync(delivery);
        await LinkAsync(host, worker);

        Assert.Empty(Attached(host));
        Assert.Equal(recorded ? 1 : 0, host.Renamer.Events.Count);
    }

    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(Now));
        host.Renamer.Install();
        await host.FinishSetupAsync();
        return host;
    }

    // One wake, on which the worker starts the job, and the job.
    private static async Task LinkAsync(WhisparrSyncHost host, RunningWorker worker)
    {
        await worker.WakeAsync();
        await host.RunJobsAsync();
    }

    // The record in the history would have a later pass leave the same download to a job once more.
    private static async Task<JsonObject> DeliverAsync(WhisparrSyncHost host, int file, int? scene = null)
    {
        var delivery = host.Whisparr.Downloads(SceneId(scene ?? file), Root + Below(file), Now);
        host.Whisparr.History.Clear();
        await host.DeliverTakenAsync(delivery);
        return delivery;
    }

    private static IEnumerable<string> Attached(WhisparrSyncHost host)
        => host.Whisparr.Requests
            .Where(sent => sent.Is(HttpMethod.Post, "command"))
            .SelectMany(sent => sent.Json!["files"]?.AsArray() ?? [])
            .Select(file => file!["path"]!.GetValue<string>());

    // Where Whisparr records each scene's file, as a path on this disk.
    private static IEnumerable<string> Recorded(WhisparrSyncHost host)
        => host.Whisparr.SceneFiles
            .Select(file => host.LibraryFolder + file["path"]!.GetValue<string>()[Root.Length..])
            .Order(StringComparer.Ordinal);

    private static async Task<IEnumerable<int>> ScenesAsync(WhisparrSyncHost host)
        => (await host.FilesAsync()).Where(file => file.VideoId is not null).Select(file => file.VideoId!.Value).Order();

    private static async Task<int> SceneOfAsync(WhisparrSyncHost host, int file)
        => (await host.FilesAsync()).Single(held => held.Path == host.LibraryFolder + Below(file)).VideoId!.Value;

    private static IEnumerable<string> Scanned(WhisparrSyncHost host, int scan)
        => host.Scans.Started[scan]!.Paths!.Order(StringComparer.Ordinal);

    private static string PathOf(WhisparrSyncHost host, string name) => host.LibraryFolder + "/arrived/" + name + ".mp4";

    private static string SceneId(int n)
        => string.Create(CultureInfo.InvariantCulture, $"55555555-5555-4555-8555-{n:D12}");

    private static string Below(int n) => string.Create(CultureInfo.InvariantCulture, $"/arrived/scene{n:D3}.mp4");
}
