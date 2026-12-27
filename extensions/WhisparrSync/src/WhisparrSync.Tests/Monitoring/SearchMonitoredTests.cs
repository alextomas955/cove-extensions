using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// Search all monitored, for one studio or performer and for a selection. Whisparr downloads what it
// finds, and it is told once. SearchRuleTests holds that nothing else searches.
public sealed class SearchMonitoredTests
{
    // Whisparr searches the scenes it monitors, so an entity it does not monitor is searched too.
    [Theory]
    [InlineData("studio", true)]
    [InlineData("studio", false)]
    [InlineData("performer", true)]
    public async Task OnePressSendsOneSearchThatNamesTheEntityByWhisparrsOwnId(string kind, bool monitored)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored);

        var view = await host.PressEntityAsync("search-all-monitored", kind: kind);

        Assert.Equal((MonitorRefusalKind.None, true, monitored), (view.Refusal, view.Present, view.Monitored));
        var held = (kind == "studio" ? host.Whisparr.Studios : host.Whisparr.Performers)[0];
        Assert.Equal(
            kind == "studio"
                ? $$"""{"studioIds":[{{held["id"]}}],"name":"StudiosSearch"}"""
                : $$"""{"performerIds":[{{held["id"]}}],"name":"PerformersSearch"}""",
            Assert.Single(host.Whisparr.Writes).Body);
    }

    [Fact]
    public async Task AStudioWhisparrDoesNotHoldIsNotSearched()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);

        var view = await host.PressEntityAsync("search-all-monitored");

        Assert.Equal((MonitorRefusalKind.InstanceHoldsNoSuchEntity, false), (view.Refusal, view.Monitored));
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task ASearchWhisparrRefusesIsReportedAsRefusedAndNotSentAgain()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Answering = Refusing;

        var view = await host.PressEntityAsync("search-all-monitored");

        Assert.Equal(MonitorRefusalKind.InstanceRefused, view.Refusal);
        Assert.Single(host.Whisparr.Writes);
    }

    // Whisparr refuses the whole command for one id it does not hold.
    [Fact]
    public async Task ASelectionIsOneSearchThatLeavesOutTheStudiosWhisparrDoesNotHold()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var absent = await host.AddStudioAsync(ExampleLibrary.OtherScene);
        var second = await host.AddStudioAsync(ExampleLibrary.OwnedScene, monitored: true);

        var progress = await host.RunSelectionAsync("searchAllMonitored", [absent, 1, second, 1]);

        Assert.Equal(
            $$"""{"studioIds":[{{host.Whisparr.Studios[0]["id"]}},{{host.Whisparr.Studios[1]["id"]}}],"name":"StudiosSearch"}""",
            Assert.Single(host.Whisparr.Writes).Body);
        Assert.Equal(
            [
                WhisparrSyncHost.Unit(absent, JobUnitOutcome.Skipped, MonitorRefusalKind.InstanceHoldsNoSuchEntity),
                WhisparrSyncHost.Unit(1, JobUnitOutcome.Succeeded),
                WhisparrSyncHost.Unit(second, JobUnitOutcome.Succeeded),
            ],
            progress.Units);
        Assert.Equal(
            "Whisparr is searching for the monitored scenes of 2 studios. 1 skipped.", progress.Summaries[^1]);
    }

    // Whisparr takes a search that names nothing, and it would read as one that found nothing.
    [Fact]
    public async Task ASelectionWhisparrHoldsNothingOfSendsNoSearch()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        var second = await host.AddStudioAsync(ExampleLibrary.OtherScene);

        var progress = await host.RunSelectionAsync("searchAllMonitored", [1, second]);

        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal("Nothing was searched. 2 studios skipped.", progress.Summaries[^1]);
        Assert.Equal(JobStatus.Completed, host.Jobs.GetAllJobs()[^1].Status);
    }

    [Fact]
    public async Task ASelectionWhoseSearchWhisparrRefusesFails()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.Answering = Refusing;

        var progress = await host.RunSelectionAsync("searchAllMonitored", [1]);

        Assert.Equal(
            [WhisparrSyncHost.Unit(1, JobUnitOutcome.Failed, MonitorRefusalKind.InstanceRefused)], progress.Units);
        Assert.Equal(
            "Nothing was searched. Whisparr refused the studio. The reason is in Whisparr's System → Log Files.",
            progress.Summaries[^1]);
        Assert.Equal(JobStatus.Failed, host.Jobs.GetAllJobs()[^1].Status);
    }

    private static HttpResponseMessage? Refusing(SentRequest sent)
        => sent.Is(HttpMethod.Post, "command") ? WhisparrDouble.Error() : null;
}
