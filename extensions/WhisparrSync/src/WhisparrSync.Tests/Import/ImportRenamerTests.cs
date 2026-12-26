using Cove.Core.Entities;
using Cove.Plugins;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// What an import leaves to do for a file that Renamer may rename. Whisparr loses a file that is renamed
// under the name it records, and downloads it again.
public sealed class ImportRenamerTests
{
    private const string Root = WhisparrDouble.RootFolder;

    private const string Scene = ExampleLibrary.OtherScene;

    private const string InTheTree = "/.wsync/" + Scene + "/Scene.2026.mp4";

    private const string OutsideTheTree = "/per-studio/Scene.2026.mp4";

    private const string LinkJob = "[Whisparr Sync] Link new downloads";

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);

    // Whisparr records it under the library's own name. The job scans it once it is linked.
    [Fact]
    public async Task ADownloadOutsideTheTreeIsLeftToAJobThatLinksItAndNotScanned()
    {
        await using var host = await StartAsync(RenamerState.Active);
        await using var worker = await StartWorkerAsync(host);

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + OutsideTheTree, At(host)));
        await worker.WakeAsync();

        Assert.Equal([LinkJob], Queued(host));
        Assert.Empty(host.Renamer.Events);
        Assert.Empty(host.Scans.Started);
    }

    [Theory]
    [InlineData(RenamerState.Absent)]
    [InlineData(RenamerState.Disabled)]
    public async Task WithRenamerNotActiveADownloadIsOnlyScanned(RenamerState state)
    {
        await using var host = await StartAsync(state);
        await using var worker = await StartWorkerAsync(host);

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + OutsideTheTree, At(host)));
        await worker.WakeAsync();

        Assert.Equal([Folder(host) + OutsideTheTree], Assert.Single(host.Scans.Started)!.Paths);
        Assert.Empty(Queued(host));
        Assert.Empty(host.Renamer.Events);
    }

    // Cove raises only a creation for a new scene, and Renamer listens for updates. Whisparr waits for the
    // answer to a delivery, and a rename can copy the file to another drive, so a pass can read the
    // record of the file while it is renamed. The scan reads the file's name when it starts.
    [Fact]
    public async Task ANewSceneThatArrivesInTheTreeIsRenamedOnceAndScannedUnderItsNewName()
    {
        await using var host = await StartAsync(RenamerState.Active);
        var folder = Folder(host);
        await using var worker = await StartWorkerAsync(host);
        var delivery = host.Whisparr.Downloads(Scene, Root + InTheTree, At(host));
        var renaming = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Renamer.Handling = async () =>
        {
            await renaming.Task;
            File.Move(folder + "/Scene.2026.mp4", folder + "/A Title.mp4");
            await host.Library.ChangeAsync<VideoFile>(
                (await host.Library.FileAtAsync(folder + "/Scene.2026.mp4"))!.Value, file => file.Basename = "A Title.mp4");
        };

        await host.DeliverTakenAsync(delivery);
        await worker.PassAsync();
        await worker.WakeAsync();
        Assert.Empty(host.Scans.Started);

        renaming.SetResult();
        await UntilScannedAsync(host, worker, scans: 1);
        Assert.Equal([folder + "/A Title.mp4"], host.Scans.Started[0]!.Paths);

        await host.DeliverTakenAsync(delivery);
        await worker.PassAsync();
        await worker.PassAsync();
        await worker.WakeAsync();

        var scene = (await host.FilesAsync()).Single(file => file.Path == folder + "/A Title.mp4").VideoId!.Value;
        Assert.Equal(new ExtensionEvent("video.updated", "video", scene), Assert.Single(host.Renamer.Events));
        Assert.Empty(Queued(host));
    }

    // Cove raised an update for it when the file was added.
    [Fact]
    public async Task ANewFileOfASceneWithDetailsRaisesNoUpdateAndIsScanned()
    {
        await using var host = await StartAsync(RenamerState.Active);
        await host.Library.SceneAsync(Scene);
        await using var worker = await StartWorkerAsync(host);

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + InTheTree, At(host)));
        await UntilScannedAsync(host, worker, scans: 1);

        Assert.Empty(host.Renamer.Events);
    }

    // Renamer names a file from the scene's details. The pass asks for them each time while the scene has
    // none, and only the one that saved them raises the update.
    [Fact]
    public async Task ASceneGivenItsDetailsByALaterPassIsRenamedThenAndOnlyOnce()
    {
        await using var host = await StartAsync(RenamerState.Active);
        await using var worker = await StartWorkerAsync(host);
        var merging = host.Metadata.Merging;
        host.Metadata.Merging = _ => Task.FromResult(false);
        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + InTheTree, At(host)));
        await worker.PassAsync();
        await worker.PassAsync();
        await worker.WakeAsync();
        var before = host.Scans.Started.Count;
        Assert.Empty(host.Renamer.Events);

        host.Metadata.Merging = merging;
        await worker.PassAsync();
        await UntilScannedAsync(host, worker, before + 1);
        await worker.PassAsync();
        await worker.WakeAsync();

        Assert.Single(host.Renamer.Events);
        Assert.Equal(before + 1, host.Scans.Started.Count);
    }

    // A link on disk does not say that Whisparr took it. The history names the download the webhook
    // brought once more, and every later pass reads that record again.
    [Fact]
    public async Task ALinkedDownloadIsLinkedAgainByThePassThatFirstReadsItsRecordAndByNoLaterOne()
    {
        await using var host = await StartAsync(RenamerState.Active);
        await using var worker = await StartWorkerAsync(host);
        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + OutsideTheTree, At(host)));
        await worker.WakeAsync();
        await host.RunJobsAsync();
        Assert.Single(WhisparrSyncHost.LinksIn(Folder(host)));

        await worker.PassAsync();
        await worker.WakeAsync();
        await host.RunJobsAsync();
        Assert.Equal([LinkJob, LinkJob], Queued(host));

        await worker.PassAsync();
        await worker.WakeAsync();
        Assert.Equal(2, Queued(host).Count());
    }

    private static async Task<WhisparrSyncHost> StartAsync(RenamerState state)
    {
        var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(Now));
        if (state is not RenamerState.Absent)
        {
            host.Renamer.Install();
        }

        if (state is RenamerState.Disabled)
        {
            await host.Renamer.DisableAsync();
        }

        await host.FinishSetupAsync();
        return host;
    }

    // The first pass only marks where the history ends.
    private static async Task<RunningWorker> StartWorkerAsync(WhisparrSyncHost host)
    {
        var worker = RunningWorker.Start(host);
        await worker.PassAsync();
        return worker;
    }

    // Renamer is told away from the delivery and the pass, so neither says when the file is left to the scan.
    private static async Task UntilScannedAsync(WhisparrSyncHost host, RunningWorker worker, int scans)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (host.Scans.Started.Count < scans)
        {
            budget.Token.ThrowIfCancellationRequested();
            await worker.WakeAsync();
        }
    }

    private static DateTimeOffset At(WhisparrSyncHost host) => host.Clock.GetUtcNow();

    private static IEnumerable<string> Queued(WhisparrSyncHost host) => host.Jobs.Enqueued.Select(job => job.Description);

    private static string Folder(WhisparrSyncHost host) => host.Configuration.CovePaths.Single().Path;
}
