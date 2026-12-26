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

    // Cove leaves out the rows that the person behind a request may not see, and says nothing about it. A
    // job works on the whole library, so it takes no person along.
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

    // The address is a stored setting that a person can change while a job waits behind another one.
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

    // A save between the checks of a job and its first request would act on a Whisparr that nothing checked.
    [Theory]
    [InlineData("entities/bulk-monitor", """{"entityType":"studios","verb":"unmonitor","entityIds":[1]}""")]
    [InlineData("entities/bulk-monitor", """{"entityType":"studios","verb":"searchAllMonitored","entityIds":[1]}""")]
    [InlineData("scenes/batch", """{"entityType":"video","verb":"unmonitor","coveIds":[1]}""")]
    [InlineData("entity/studio/1/add-all-missing", null)]
    [InlineData("entity/studio/1/reflect-owned", null)]
    public async Task AJobWhoseWhisparrIsReplacedAfterItsChecksSendsNothingToTheOther(string route, string? body)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        await host.PostAsync<JsonObject>(route, body is null ? null : JsonNode.Parse(body));
        host.Whisparr.Forget();
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Get, "config/host")
            ? host.MoveConnectionAsync("http://elsewhere:6969")
            : Task.CompletedTask;

        await host.RunJobsAsync();

        Assert.All(host.Whisparr.Requests, sent => Assert.Equal("whisparr", sent.Address.Host));
        Assert.Empty(host.Whisparr.Writes);
        var job = Assert.Single(host.Jobs.GetAllJobs());
        Assert.Equal((JobStatus.Failed, ConnectionChangedException.Reason), (job.Status, job.Error));
    }

    private static JobQueue Queue(WhisparrSyncHost host) => host.Services.GetRequiredService<JobQueue>();

    private static (string Id, bool Started) Start(JobQueue queue, JobStatus[] unless, Action? working = null)
        => queue.EnqueueUnless<EntityNamePort>(unless, "a-job", "Do one thing", (_, _, _) =>
        {
            working?.Invoke();
            return Task.CompletedTask;
        }, exclusive: true);
}
