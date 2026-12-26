using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// Whisparr answers an add with a created status and an echo that drops the monitored field. A
// click recovers because the browser reads the entity back; a batch has no browser, so the unit is
// classified from a read rather than from the write's status.
public sealed class BulkReadBackTests
{
    private const string Studios = "studios";

    // Each carries the date gate of Future Scenes, the scope every selection here asks for, so a
    // scope write is sent only where a case asks for the other one.
    private const string HeldMonitored =
        """{"id":1,"foreignId":"44e8ac11-9ed4-42e5-a9f4-bc2c138a5a6e","monitored":true,"afterDate":"2026-09-03"}""";

    private const string HeldUnmonitored =
        """{"id":1,"foreignId":"44e8ac11-9ed4-42e5-a9f4-bc2c138a5a6e","monitored":false,"afterDate":"2026-09-03"}""";

    private const string HeldMonitoredAtAllScenes =
        """{"id":1,"foreignId":"44e8ac11-9ed4-42e5-a9f4-bc2c138a5a6e","monitored":true}""";

    // The add answer drops the monitored field.
    private const string AcceptedWithTheFieldDropped =
        """{"id":1,"foreignId":"44e8ac11-9ed4-42e5-a9f4-bc2c138a5a6e"}""";

    private const string NotHeld = "";

    [Fact]
    public async Task AnAcceptedAddWhoseReadBackReportsNotMonitoredIsNotSucceededAndIsCountedAsFailed()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(
                nameof(IWhisparrClient.AddMonitoredStudioAsync),
                RecordingWhisparrClient.Json(201, AcceptedWithTheFieldDropped))
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(404, NotHeld),
                RecordingWhisparrClient.Json(200, HeldUnmonitored));
        var studio = await host.SeedIdentifiedStudioAsync();
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "monitor", studio);
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.RunEnqueuedBatchAsync(progress));

        var unit = Assert.Single(progress.Units);
        Assert.Equal(JobUnitOutcome.Failed, unit.Outcome);
        Assert.Equal(nameof(MonitorRefusalKind.InstanceDidNotReportTheChange), unit.Message);
        Assert.Equal("Nothing was monitored. 1 studio failed.", Assert.Single(progress.Summaries));
    }

    [Fact]
    public async Task AnAcceptedAddWhoseReadBackReportsMonitoredIsSucceeded()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(404, NotHeld),
            RecordingWhisparrClient.Json(200, HeldMonitored));
        var studio = await host.SeedIdentifiedStudioAsync();
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "monitor", studio);
        host.ChangeSetupAfterTheRunStarts(MonitorHost.NotReady);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(JobUnitOutcome.Succeeded, Assert.Single(progress.Units, unit => unit.UnitId != "linking").Outcome);
        Assert.StartsWith(
            "1 studio monitored.", Assert.Single(progress.Summaries), StringComparison.Ordinal);
    }

    // A failed read-back leaves the instance state unknown, which is not evidence the monitor took.
    [Fact]
    public async Task AReadBackThatItselfFailsIsNotSucceeded()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(404, NotHeld),
            RecordingWhisparrClient.Json(500, NotHeld));
        var studio = await host.SeedIdentifiedStudioAsync();
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "monitor", studio);
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.RunEnqueuedBatchAsync(progress));

        var unit = Assert.Single(progress.Units);
        Assert.Equal(JobUnitOutcome.Failed, unit.Outcome);
        Assert.Equal(nameof(MonitorRefusalKind.InstanceDidNotReportTheChange), unit.Message);
        Assert.Equal("Nothing was monitored. 1 studio failed.", Assert.Single(progress.Summaries));
    }

    [Fact]
    public async Task AFlipOnAnEntityTheInstanceHoldsIsAlsoClassifiedFromAReadBack()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.SetStudioMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(200, HeldUnmonitored),
            RecordingWhisparrClient.Json(200, HeldUnmonitored));
        var studio = await host.SeedIdentifiedStudioAsync();
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "monitor", studio);
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.RunEnqueuedBatchAsync(progress));

        Assert.Contains(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.SetStudioMonitoredAsync)
                && call.Monitored == true);
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
    }

    // The instance reads a catalogue unprompted only on an add and on its daily refresh, so a
    // selection asks for the read of each entity it turns monitoring on for.
    [Fact]
    public async Task AFlipTheInstanceThenReportsMonitoredIsSucceededAndAsksForTheCatalogue()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.SetStudioMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(201, "{}"));
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(200, HeldUnmonitored),
            RecordingWhisparrClient.Json(200, HeldMonitored));
        var studio = await host.SeedIdentifiedStudioAsync();
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "monitor", studio);
        host.ChangeSetupAfterTheRunStarts(MonitorHost.NotReady);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(JobUnitOutcome.Succeeded, Assert.Single(progress.Units, unit => unit.UnitId != "linking").Outcome);
        var refresh = Assert.Single(
            host.Client.Acting, call => call.Verb == nameof(IWhisparrClient.RefreshCatalogueAsync));
        Assert.Equal((WhisparrEntityKind.Studio, 1), (refresh.Kind, refresh.EntityId));
    }

    // A scope row moves a studio the instance already monitors to that scope, and the unit counts
    // as succeeded only when the instance, read again, reports the scope asked for.
    [Theory]
    [InlineData(HeldMonitoredAtAllScenes, JobUnitOutcome.Succeeded)]
    [InlineData(HeldMonitored, JobUnitOutcome.Failed)]
    public async Task AScopeRowSetsItsScopeOnAMonitoredStudioAndCountsFromTheReadBack(
        string readBack, JobUnitOutcome outcome)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(IWhisparrClient.SetStudioScopeAsync), RecordingWhisparrClient.Json(202, "{}"));
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(200, HeldMonitored),
            RecordingWhisparrClient.Json(200, readBack));
        var studio = await host.SeedIdentifiedStudioAsync();
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(
            $$"""{"entityType":"{{Studios}}","verb":"monitor","scope":"allScenes","entityIds":[{{studio}}]}""");
        host.ChangeSetupAfterTheRunStarts(MonitorHost.NotReady);
        var failure = await Record.ExceptionAsync(() => host.RunEnqueuedBatchAsync(progress));

        Assert.Equal(outcome is JobUnitOutcome.Failed, failure is InvalidOperationException);
        var write = Assert.Single(
            host.Client.Acting, call => call.Verb == nameof(IWhisparrClient.SetStudioScopeAsync));
        Assert.Equal((1, MonitorScope.AllScenes), (write.EntityId, write.Scope));
        Assert.DoesNotContain(nameof(IWhisparrClient.SetStudioMonitoredAsync), host.Client.Verbs);
        Assert.DoesNotContain(nameof(IWhisparrClient.RefreshCatalogueAsync), host.Client.Verbs);
        Assert.Equal(outcome, Assert.Single(progress.Units, unit => unit.UnitId != "linking").Outcome);
    }

    [Fact]
    public async Task UnmonitorCountsAStudioAlreadyUnmonitoredApartAndSkipsOneWhisparrDoesNotHave()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(IWhisparrClient.SetStudioMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(200, HeldMonitored),
            RecordingWhisparrClient.Json(200, HeldUnmonitored),
            RecordingWhisparrClient.Json(404, NotHeld));
        int[] studios =
        [
            await host.SeedIdentifiedStudioAsync(),
            await host.SeedIdentifiedStudioAsync(),
            await host.SeedIdentifiedStudioAsync(),
        ];
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "unmonitor", studios);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(
            "1 studio unmonitored, 1 already unmonitored, 1 skipped.",
            Assert.Single(progress.Summaries));
        Assert.Equal(
            [JobUnitOutcome.Succeeded, JobUnitOutcome.Succeeded, JobUnitOutcome.Skipped],
            progress.Units.Select(unit => unit.Outcome));
    }

    [Theory]
    [InlineData("futureScenes", HeldMonitored)]
    [InlineData("allScenes", HeldMonitoredAtAllScenes)]
    public async Task MonitorCountsAStudioAlreadyMonitoredAtThatScopeApart(string scope, string held)
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(IWhisparrClient.ReadStudioAsync), RecordingWhisparrClient.Json(200, held));
        var studio = await host.SeedIdentifiedStudioAsync();
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(
            $$"""{"entityType":"{{Studios}}","verb":"monitor","scope":"{{scope}}","entityIds":[{{studio}}]}""");
        host.ChangeSetupAfterTheRunStarts(MonitorHost.NotReady);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.StartsWith(
            "Nothing was monitored. 1 studio already monitored.",
            Assert.Single(progress.Summaries),
            StringComparison.Ordinal);
    }

    // The whole ordered call log is asserted rather than a count of one verb, so a request added
    // anywhere in the sequence fails here.
    [Fact]
    public async Task AOneEntityBatchReadsTheEntityTwiceAndNoMore()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(404, NotHeld),
            RecordingWhisparrClient.Json(200, HeldMonitored));
        var studio = await host.SeedIdentifiedStudioAsync();

        await host.PostBulkAsync(Studios, "monitor", studio);
        host.ChangeSetupAfterTheRunStarts(MonitorHost.NotReady);
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadMetadataSourceAsync),
                nameof(IWhisparrClient.ReadStudioAsync),
                nameof(IWhisparrClient.ReadQualityProfilesAsync),
                nameof(IWhisparrClient.ReadRootFoldersAsync),
                nameof(IWhisparrClient.AddMonitoredStudioAsync),
                nameof(IWhisparrClient.RefreshCatalogueAsync),
                nameof(IWhisparrClient.ReadStudioAsync),
            ],
            host.Client.Verbs);
    }

    [Fact]
    public async Task TheSingleEntityRouteIsClassifiedFromTheSameReadBack()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client
            .Answering(
                nameof(IWhisparrClient.AddMonitoredStudioAsync),
                RecordingWhisparrClient.Json(201, AcceptedWithTheFieldDropped))
            .Answering(
                nameof(IWhisparrClient.ReadStudioAsync),
                RecordingWhisparrClient.Json(404, NotHeld),
                RecordingWhisparrClient.Json(200, HeldUnmonitored));
        var studio = await host.SeedIdentifiedStudioAsync();

        var view = await host.MonitorAsync(studio);

        Assert.False(view.Monitored);
        Assert.Equal(MonitorRefusalKind.InstanceDidNotReportTheChange, view.Refusal);
    }
}
