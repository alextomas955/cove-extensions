using System.Collections.Concurrent;
using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Library;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Scene;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Invariants;

// Cove leaves out the rows that the person behind a request may not see, and says nothing about it. A job
// works on the whole library, so it takes no person along.
public sealed class JobPrincipalTests
{
    // Each job reads the library between its requests to Whisparr, so the requests say who it runs as.
    [Fact]
    public async Task EveryJobRunsAsSystem()
    {
        var seen = new ConcurrentBag<(string Job, PrincipalKind? As)>();
        await Parallel.ForEachAsync(Starts(), Ct, async (start, _) =>
        {
            await using var host = await StartAsync();
            await start(host);
            var principals = host.Services.GetRequiredService<ICurrentPrincipalAccessor>();
            host.Whisparr.Arriving = _ =>
            {
                var running = host.Jobs.GetAllJobs().Single(job => job.Status == JobStatus.Running);
                seen.Add((running.Type.Split(':')[^1], principals.Current?.Kind));
                return Task.CompletedTask;
            };
            await host.RunJobsAsync();
        });

        Assert.Equal(
            new[]
            {
                AddAllMissingJob.JobId,
                MissingBulkJob.JobId,
                MissingMonitorAllJob.JobId,
                MonitoringBulkJob.JobId,
                ReflectOwnedJob.AddedFilesJobId,
                ReflectOwnedJob.DownloadsJobId,
                ReflectOwnedJob.JobId,
                SceneBatchJob.JobId,
                SyncLibraryJob.JobId,
                SyncPreviewJob.JobId,
            }.Select(job => (job, (PrincipalKind?)PrincipalKind.System)).Order(),
            seen.Distinct().Order());
    }

    // The worker shows Whisparr's hidden performers of a scene it has just imported, by itself.
    [Fact]
    public async Task TheWorkerListsPerformersAsSystem()
    {
        await using var host = await StartAsync();
        await using var worker = await RunningWorker.StartWithAPassAsync(host);
        var principals = host.Services.GetRequiredService<ICurrentPrincipalAccessor>();
        var seen = new ConcurrentQueue<(string Request, PrincipalKind? As)>();
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Route.StartsWith("performer/", StringComparison.Ordinal))
            {
                seen.Enqueue((sent.ToString(), principals.Current?.Kind));
            }

            return Task.CompletedTask;
        };
        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            ExampleLibrary.OwnedScene, WhisparrDouble.RootFolder + "/arrived/scene.mp4", host.Clock.GetUtcNow()));

        await worker.WakeAsync();

        Assert.Equal(
            [("POST performer/list", PrincipalKind.System), ("PUT performer/editor", PrincipalKind.System)], seen);
    }

    // The files are linked by then, so the part of the job that ran as System to link them is over.
    [Fact]
    public async Task RenamerIsToldOfALinkedDownloadAsSystem()
    {
        await using var host = await StartAsync();
        await DeliverAsync(host);
        var principals = host.Services.GetRequiredService<ICurrentPrincipalAccessor>();
        var told = new List<PrincipalKind?>();
        host.Renamer.Handling = () =>
        {
            told.Add(principals.Current?.Kind);
            return Task.CompletedTask;
        };

        await host.RunJobsAsync();

        Assert.Equal([PrincipalKind.System], told);
    }

    private static Task<WhisparrSyncHost> StartAsync()
        => ExampleLibrary.StartAsync(held: true, monitored: false, new MovableClock(DateTimeOffset.UtcNow));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Every route, and the two things that start a job with nobody at the screen.
    private static IEnumerable<Func<WhisparrSyncHost, Task>> Starts()
        => MountedRoutes.Cases
            .SelectMany(route => route.Kinds.Select(kind => (Func<WhisparrSyncHost, Task>)(async host =>
            {
                using var request = route.Request(host, kind);
                using var answered = await host.Http.SendAsync(request, Ct);
            })))
            .Append(EndAScanAsync)
            .Append(DeliverAsync);

    private static async Task EndAScanAsync(WhisparrSyncHost host)
    {
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with
        {
            LinkAfterScan = new LinkAfterScanMark { AddedAtUtc = DateTimeOffset.UnixEpoch, FileId = 0 },
        });
        await host.EndLibraryScanAsync();
    }

    private static async Task DeliverAsync(WhisparrSyncHost host)
    {
        host.Renamer.Install();
        await host.DeliverTakenAsync(host.Whisparr.Downloads(
            ExampleLibrary.OtherScene, WhisparrDouble.RootFolder + "/arrived/scene.mp4", host.Clock.GetUtcNow()));
        await RunningWorker.RunOnePassAsync(host);
    }
}
