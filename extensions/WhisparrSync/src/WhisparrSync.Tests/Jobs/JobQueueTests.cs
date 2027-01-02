using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Jobs;

public sealed class JobQueueTests
{
    private static readonly JobStatus[] Waiting = [JobStatus.Pending];

    private static readonly JobStatus[] WaitingOrRunning = [JobStatus.Pending, JobStatus.Running];

    // Cove leaves out the rows that the account behind a request may not see, and says nothing
    // about it.
    [Fact]
    public async Task AJobRunsAsSystemAndNotAsThePersonWhoStartedIt()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var principals = host.Services.GetRequiredService<ICurrentPrincipalAccessor>();
        principals.Set(CovePrincipal.Anonymous());
        PrincipalKind? ranAs = null;
        Queue(host).Enqueue<EntityNamePort>("a-job", "Do one thing", (_, _, _) =>
        {
            ranAs = principals.Current?.Kind;
            return Task.CompletedTask;
        }, exclusive: true);

        await host.RunJobsAsync();

        Assert.Equal((PrincipalKind.System, PrincipalKind.Anonymous), (ranAs, principals.Current?.Kind));
        var job = Assert.Single(host.Jobs.Enqueued);
        Assert.Equal(
            ("[Whisparr Sync] Do one thing", "a-job", true),
            (job.Description, job.Type.Split(':')[^1], job.Exclusive));
    }

    [Fact]
    public async Task AJobIsStartedOnceForEachStatusItIsHeldBackFor()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var queue = Queue(host);
        (string Id, bool Started) whileWaiting = default, whileRunning = default, behindIt = default;
        var first = Start(queue, WaitingOrRunning, () =>
        {
            whileRunning = Start(queue, WaitingOrRunning);
            behindIt = Start(queue, Waiting);
        });
        whileWaiting = Start(queue, Waiting);

        await host.RunJobsAsync();
        var afterwards = Start(queue, WaitingOrRunning);

        Assert.True(first.Started);
        Assert.Equal((first.Id, false), whileWaiting);
        Assert.Equal((first.Id, false), whileRunning);
        Assert.True(behindIt.Started);
        Assert.True(afterwards.Started);
        Assert.Equal(3, host.Jobs.Enqueued.Count);
    }

    // The address is a stored setting that the user can change while a job waits behind another
    // one.
    [Fact]
    public async Task AJobActsOnTheWhisparrThatIsStoredWhenItStarts()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        await host.PostAsync<JobEnqueued>(
            "entities/bulk-monitor", new { entityType = "studios", verb = "unmonitor", entityIds = new[] { 1 } });
        await host.MoveConnectionAsync("http://whisparr:7000");
        host.Whisparr.Forget();

        await host.RunJobsAsync();

        Assert.Equal(JobStatus.Completed, Assert.Single(host.Jobs.GetAllJobs()).Status);
        Assert.Single(host.Whisparr.Writes);
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Address.Port == new Uri(WhisparrDouble.Address).Port);
    }

    // A route for each job that the user starts and that changes something in Whisparr.
    public static TheoryData<string, string?> EveryJob => new()
    {
        { "entities/bulk-monitor", """{"entityType":"studios","verb":"unmonitor","entityIds":[1]}""" },
        { "entities/bulk-monitor", """{"entityType":"studios","verb":"searchAllMonitored","entityIds":[1]}""" },
        { "entities/bulk-monitor", """{"entityType":"studios","verb":"syncScenes","entityIds":[1]}""" },
        { "scenes/batch", """{"entityType":"video","verb":"unmonitor","coveIds":[1]}""" },
        { "scenes/batch", """{"entityType":"video","verb":"sync","coveIds":[1]}""" },
        { "entity/studio/1/sync-scenes", null },
        { "scene/1/link-file", null },
        { "entity/studio/1/missing/bulk-monitor", Missing("unmonitor") },
        { "entity/studio/1/missing/bulk-monitor", Missing("search") },
        { "entity/studio/1/missing/unmonitor-all", null },
        { "sync/run", null },
    };

    // A job can wait behind a long one. With a folder for each scene, Whisparr would
    // delete the folder of a scene with the scene.
    [Theory]
    [MemberData(nameof(EveryJob))]
    public async Task AJobWhoseSetupIsUndoneBeforeItStartsSendsNothingAndSaysWhy(string route, string? body)
    {
        await using var host = await QueuedAsync(route, body);
        host.Whisparr.Naming["sceneFolderFormat"] = WhisparrDouble.FolderForEachScene;

        var ran = await host.RunJobsAsync();

        Assert.Empty(host.Whisparr.Writes);
        Assert.Empty(ran.Summaries);
        Assert.Equal((0d, null), Assert.Single(ran.Reports));
        Assert.Single(host.Jobs.Enqueued);
        Assert.Equal(JobStatus.Failed, host.LastJob.Status);
        Assert.StartsWith(
            "Whisparr Sync setup is not finished. Fix the Scene folders check in Settings → Extensions → "
                + "Whisparr Sync. ",
            host.LastJob.Error,
            StringComparison.Ordinal);
    }

    // A save between the checks of a job and its first request would act on a Whisparr that nothing checked.
    [Theory]
    [MemberData(nameof(EveryJob))]
    public async Task AJobWhoseWhisparrIsReplacedAfterItsChecksSendsNothingToTheOther(string route, string? body)
    {
        await using var host = await QueuedAsync(route, body);
        host.Whisparr.AtTheEndOfTheChecks(() => host.MoveConnectionAsync("http://elsewhere:6969"));

        await host.RunJobsAsync();

        Assert.All(host.Whisparr.Requests, sent => Assert.Equal("whisparr", sent.Address.Host));
        Assert.Empty(host.Whisparr.Writes);
        var job = Assert.Single(host.Jobs.GetAllJobs());
        Assert.Equal((JobStatus.Failed, ConnectionChangedException.Reason), (job.Status, job.Error));
    }

    private static string Missing(string verb)
        => $$"""{"verb":"{{verb}}","providerSceneIds":["{{ExampleLibrary.OtherScene}}"]}""";

    private static async Task<WhisparrSyncHost> QueuedAsync(string route, string? body)
    {
        var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        await host.PostAsync<JsonObject>(route, body is null ? null : JsonNode.Parse(body));
        host.Whisparr.Forget();
        return host;
    }

    private static JobQueue Queue(WhisparrSyncHost host) => host.Services.GetRequiredService<JobQueue>();

    private static (string Id, bool Started) Start(JobQueue queue, JobStatus[] unless, Action? working = null)
        => queue.EnqueueUnless<EntityNamePort>(unless, "a-job", "Do one thing", (_, _, _) =>
        {
            working?.Invoke();
            return Task.CompletedTask;
        }, exclusive: true);
}
