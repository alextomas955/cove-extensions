using System.Net;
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

        Assert.Equal((queued.JobId, BulkJobState.Pending), (status.Id, status.Status));

        await host.RunJobsAsync();

        Assert.Equal(
            BulkJobState.Completed, (await host.GetAsync<BulkJobStatus>("job-status/" + queued.JobId)).Status);
    }
}
