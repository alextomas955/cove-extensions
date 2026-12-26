using System.Globalization;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Import;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// The scan that makes the previews of what was imported. Cove puts each one in its queue as a job of its
// own, so the files of one burst share one.
public sealed class FollowUpScanTests
{
    private const string Root = WhisparrDouble.RootFolder;

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The worker wakes while the files still come in.
    [Fact]
    public async Task FilesDeliveredTogetherAreScannedOnceTogetherWhenNoMoreCome()
    {
        await using var host = await StartAsync();
        await using var worker = await StartWorkerAsync(host);
        for (var file = 0; file < 3; file++)
        {
            await DeliverAsync(host, file);
            await worker.WakeAsync(FollowUpScanCoalescer.QuietPeriod - TimeSpan.FromMilliseconds(1));
        }

        await host.DeliverTakenAsync(host.Whisparr.Reports(SceneId(9), Root + Below(9), 20, Now));
        Assert.Empty(host.Scans.Started);

        await worker.WakeAsync(TimeSpan.FromMilliseconds(1));
        Assert.Equal([Path(host, 0), Path(host, 1), Path(host, 2)], Scanned(host, 0));

        await DeliverAsync(host, 3);
        await worker.WakeAsync();
        Assert.Equal([Path(host, 3)], Scanned(host, 1));

        await worker.WakeAsync();
        Assert.Equal(2, host.Scans.Started.Count);
    }

    // A burst that never falls quiet would wait for ever. Cove hands the whole stored value to its
    // settings page, so the batch is not kept in it.
    [Fact]
    public async Task AFullBatchIsScannedWithoutWaiting()
    {
        await using var host = await StartAsync();
        await HoldAsync(host, FollowUpScanCoalescer.PendingCeiling);

        await DeliverAsync(host, 0);
        var stored = await host.StoredBlobAsync();
        await DeliverAsync(host, from: 1, until: FollowUpScanCoalescer.PendingCeiling - 1);
        Assert.Empty(host.Scans.Started);
        Assert.Equal(stored, await host.StoredBlobAsync());

        await DeliverAsync(host, FollowUpScanCoalescer.PendingCeiling - 1);
        Assert.Equal(FollowUpScanCoalescer.PendingCeiling, Scanned(host, 0).Count());
    }

    // Cove tells Renamer of a new file by itself, and nothing says when Renamer is done with it.
    [Fact]
    public async Task WithRenamerActiveAFullBatchStillWaitsAndIsThenScannedInParts()
    {
        await using var host = await StartAsync();
        host.Renamer.Install();
        await using var worker = await StartWorkerAsync(host);
        await HoldAsync(host, FollowUpScanCoalescer.PendingCeiling + 1);

        // Outside the tree a job would link them first.
        for (var file = 0; file <= FollowUpScanCoalescer.PendingCeiling; file++)
        {
            await host.DeliverTakenAsync(host.Whisparr.Downloads(
                SceneId(file), $"{Root}/.wsync/{SceneId(file)}/scene{file:D3}.mp4", Now));
        }

        Assert.Empty(host.Scans.Started);

        await worker.WakeAsync();
        Assert.Equal([FollowUpScanCoalescer.PendingCeiling, 1], host.Scans.Started.Select(scan => scan!.Paths!.Count));
    }

    [Fact]
    public async Task TheScanTakesTheNamesTheFilesHaveWhenItStartsAndLeavesOutOneThatIsGone()
    {
        await using var host = await StartAsync();
        await using var worker = await StartWorkerAsync(host);
        await DeliverAsync(host, from: 0, until: 2);
        await host.Library.ChangeAsync<VideoFile>(
            (await host.Library.FileAtAsync(Path(host, 0)))!.Value, file => file.Basename = "A Title.mp4");
        await RemoveAsync(host, 1);

        await worker.WakeAsync();
        Assert.Equal([Path(host, 0).Replace("scene000", "A Title", StringComparison.Ordinal)], Scanned(host, 0));
        Assert.True(Assert.Single(host.Scans.Started)!.IncludeUnchangedFilesInAssetGeneration);

        await DeliverAsync(host, 2);
        await RemoveAsync(host, 2);
        await worker.WakeAsync();
        Assert.Single(host.Scans.Started);
        Assert.DoesNotContain(host.Log.Lines, line => line.Level >= LogLevel.Warning);
    }

    // Cove without an importer refuses the file itself. This is a file the library already had.
    [Fact]
    public async Task AScanCoveCannotStartIsLoggedOnce()
    {
        await using var host = await WhisparrSyncHost.StartAsync(
            clock: new MovableClock(Now), alsoReplacing: services => services.AddScoped<IScanService>(_ => null!));
        await host.FinishSetupAsync();
        await using var worker = await StartWorkerAsync(host);
        await HoldAsync(host, 1);

        await DeliverAsync(host, 0);
        await worker.WakeAsync();
        await worker.WakeAsync();

        Assert.Equal(
            [LogLevel.Warning],
            host.Log.Lines
                .Where(line => line.Message.Contains("no follow-up scan could be started over 1", StringComparison.Ordinal))
                .Select(line => line.Level));
    }

    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(Now));
        await host.FinishSetupAsync();
        return host;
    }

    // The first wake of a worker runs a pass, which ends a batch wherever it is.
    private static async Task<RunningWorker> StartWorkerAsync(WhisparrSyncHost host)
    {
        var worker = RunningWorker.Start(host);
        await worker.PassAsync();
        return worker;
    }

    // Files the library already has, which a delivery leaves to the scan as well. Nothing is imported.
    private static async Task HoldAsync(WhisparrSyncHost host, int files)
    {
        var scene = await host.Library.SceneAsync(ExampleLibrary.OwnedScene);
        for (var file = 0; file < files; file++)
        {
            await host.Library.FileAsync(Path(host, file), scene);
        }
    }

    private static async Task DeliverAsync(WhisparrSyncHost host, int from, int until)
    {
        for (var file = from; file < until; file++)
        {
            await DeliverAsync(host, file);
        }
    }

    private static Task DeliverAsync(WhisparrSyncHost host, int file)
        => host.DeliverTakenAsync(host.Whisparr.Downloads(SceneId(file), Root + Below(file), Now));

    private static async Task RemoveAsync(WhisparrSyncHost host, int file)
    {
        var row = await host.Library.FileAtAsync(Path(host, file));
        await using var db = host.NewContext();
        db.Remove((await db.FindAsync<VideoFile>([row!.Value], Ct))!);
        await db.SaveChangesAsync(Ct);
    }

    private static IEnumerable<string> Scanned(WhisparrSyncHost host, int scan)
        => host.Scans.Started[scan]!.Paths!.Order(StringComparer.Ordinal);

    private static string Path(WhisparrSyncHost host, int file) => host.Configuration.CovePaths.Single().Path + Below(file);

    private static string SceneId(int file)
        => string.Create(CultureInfo.InvariantCulture, $"44444444-4444-4444-8444-{file:D12}");

    private static string Below(int file) => string.Create(CultureInfo.InvariantCulture, $"/scene{file:D3}.mp4");
}
