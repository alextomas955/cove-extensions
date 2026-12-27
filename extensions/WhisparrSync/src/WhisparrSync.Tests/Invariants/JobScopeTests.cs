using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Invariants;

// Cove takes an extension down while its jobs run. It keeps the services of the extension for as long as
// a scope that it counts is open, and it counts only the scopes of its own factory.
public sealed class JobScopeTests
{
    [Fact]
    public async Task AJobThatRunsWhileCoveTakesTheExtensionDownFinishes()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        await host.PostAsync<SyncEnqueued>("sync/preview");
        host.Whisparr.Arriving = _ =>
        {
            host.TakeTheExtensionDown();
            return Task.CompletedTask;
        };

        var ran = await host.RunJobsAsync();

        var job = host.Jobs.GetAllJobs()[^1];
        Assert.Equal((JobStatus.Completed, null), (job.Status, job.Error));
        Assert.Equal(
            ["0 not yet in Whisparr, 1 already in Whisparr (1 with no file recorded)."],
            ran.Summaries);
    }
}
