using System.Net;
using Cove.Core.Auth;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Jobs;

public sealed class JobStatusRouteTests
{
    // An answer that says the caller may not read it would confirm that the job is there.
    [Theory]
    [InlineData("a-job-of-another-extension")]
    [InlineData("no-such-job")]
    public async Task AJobOfAnotherExtensionIsAnsweredAsOneThatIsNotThere(string jobId)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.Jobs.Holding("a-job-of-another-extension", "ext:com.example.other:their-batch");

        using var answered = await host.Http.GetAsync(
            host.Route("job-status/" + jobId), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, answered.StatusCode);
    }

    [Fact]
    public async Task AJobOfThisExtensionIsReportedWhileItWaitsAndOnceItEnds()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var queued = await host.PostAsync<JobEnqueued>(
            "entities/bulk-monitor", new { entityType = "studios", verb = "unmonitor", entityIds = new[] { 1 } });

        var status = await host.GetAsync<BulkJobStatus>("job-status/" + queued.JobId);

        Assert.Equal(BulkJobState.Pending, status.Status);

        await host.RunJobsAsync();

        Assert.Equal(
            BulkJobState.Completed, (await host.GetAsync<BulkJobStatus>("job-status/" + queued.JobId)).Status);
    }

    // What a job says names what its user is doing with the library.
    [Fact]
    public async Task AJobSomebodyElseStartedIsAnsweredAsOneThatIsNotThere()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var queued = await host.PostAsync<JobEnqueued>(
            "entities/bulk-monitor", new { entityType = "studios", verb = "unmonitor", entityIds = new[] { 1 } });
        host.Caller = SomebodyElse;

        using var answered = await host.Http.GetAsync(
            host.Route("job-status/" + queued.JobId), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, answered.StatusCode);
    }

    // A press while a library sync runs is answered with that sync, whoever started it.
    [Fact]
    public async Task ALibrarySyncSomebodyElseStartedCanBeFollowed()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var first = await host.PostAsync<SyncEnqueued>("sync/run");
        host.Caller = SomebodyElse;
        var second = await host.PostAsync<SyncEnqueued>("sync/run");

        var status = await host.GetAsync<BulkJobStatus>("job-status/" + second.JobId);

        Assert.Equal((first.JobId, SyncRefusalKind.AlreadyRunning), (second.JobId, second.Refusal));
        Assert.Equal(BulkJobState.Pending, status.Status);
    }

    // The page shows the progress of one count, so a press while one runs is answered with that count.
    [Fact]
    public async Task ACountSomebodyElseStartedIsJoinedAndCanBeFollowed()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var first = await host.PostAsync<SyncEnqueued>("sync/preview");
        host.Caller = SomebodyElse;
        var second = await host.PostAsync<SyncEnqueued>("sync/preview");

        var status = await host.GetAsync<BulkJobStatus>("job-status/" + second.JobId);

        Assert.Equal((first.JobId, SyncRefusalKind.None), (second.JobId, second.Refusal));
        Assert.Equal(BulkJobState.Pending, status.Status);
        Assert.Single(host.Jobs.Enqueued);
    }

    // With authentication off, Cove gives every request one principal and names no owner for it.
    [Fact]
    public async Task WhereCoveNamesNoOwnerAJobIsStillReported()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Caller = Principal(1, PrincipalKind.System);
        var queued = await host.PostAsync<JobEnqueued>(
            "entities/bulk-monitor", new { entityType = "studios", verb = "unmonitor", entityIds = new[] { 1 } });

        var status = await host.GetAsync<BulkJobStatus>("job-status/" + queued.JobId);

        Assert.Equal(BulkJobState.Pending, status.Status);
    }

    private static CovePrincipal SomebodyElse => Principal(2, PrincipalKind.User);

    private static CovePrincipal Principal(int userId, PrincipalKind kind)
        => new()
        {
            UserId = userId,
            Username = "somebody",
            Kind = kind,
            Roles = new HashSet<string>(),
            Permissions = new HashSet<string> { "*" },
        };
}
