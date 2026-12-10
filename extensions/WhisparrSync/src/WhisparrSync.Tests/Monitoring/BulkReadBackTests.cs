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
    public async Task AnAcceptedAddWhoseReadBackReportsNotMonitoredIsNotSucceededAndIsCountedAsRefused()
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
        await host.RunEnqueuedBatchAsync(progress);

        var unit = Assert.Single(progress.Units);
        Assert.Equal(JobUnitOutcome.Failed, unit.Outcome);
        Assert.Equal(nameof(MonitorRefusalKind.InstanceDidNotReportTheChange), unit.Message);
        Assert.Equal((1d, "0 applied, 1 refused."), Assert.Single(progress.Reports));
    }

    [Fact]
    public async Task AnAcceptedAddWhoseReadBackReportsMonitoredIsSucceeded()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.ReadHardlinkSettingAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(404, NotHeld),
            RecordingWhisparrClient.Json(200, HeldMonitored));
        var studio = await host.SeedIdentifiedStudioAsync();
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "monitor", studio);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(JobUnitOutcome.Succeeded, Assert.Single(progress.Units).Outcome);
        Assert.Equal(
            (1d, "1 applied, 0 refused. No files were handed to Whisparr: its hard-link setting could not be read."),
            Assert.Single(progress.Reports));
    }

    // A failed read-back leaves the instance state unknown, which is not evidence the monitor took.
    [Fact]
    public async Task AReadBackThatItselfFailsIsNotSucceededAndDoesNotFailTheBatch()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(404, NotHeld),
            RecordingWhisparrClient.Json(500, NotHeld));
        var studio = await host.SeedIdentifiedStudioAsync();
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "monitor", studio);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.Equal((1d, "0 applied, 1 refused."), Assert.Single(progress.Reports));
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
        await host.RunEnqueuedBatchAsync(progress);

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
        host.Client.Answering(nameof(RecordingWhisparrClient.ReadHardlinkSettingAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(nameof(RecordingWhisparrClient.SetStudioMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(nameof(IWhisparrClient.RefreshCatalogueAsync), RecordingWhisparrClient.Json(201, "{}"));
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(200, HeldUnmonitored),
            RecordingWhisparrClient.Json(200, HeldMonitored));
        var studio = await host.SeedIdentifiedStudioAsync();
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "monitor", studio);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(JobUnitOutcome.Succeeded, Assert.Single(progress.Units).Outcome);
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
        host.Client.Answering(nameof(RecordingWhisparrClient.ReadHardlinkSettingAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(nameof(IWhisparrClient.SetStudioScopeAsync), RecordingWhisparrClient.Json(202, "{}"));
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(200, HeldMonitored),
            RecordingWhisparrClient.Json(200, readBack));
        var studio = await host.SeedIdentifiedStudioAsync();
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(
            $$"""{"entityType":"{{Studios}}","verb":"monitor","scope":"allScenes","entityIds":[{{studio}}]}""");
        await host.RunEnqueuedBatchAsync(progress);

        var write = Assert.Single(
            host.Client.Acting, call => call.Verb == nameof(IWhisparrClient.SetStudioScopeAsync));
        Assert.Equal((1, MonitorScope.AllScenes), (write.EntityId, write.Scope));
        Assert.DoesNotContain(nameof(IWhisparrClient.SetStudioMonitoredAsync), host.Client.Verbs);
        Assert.DoesNotContain(nameof(IWhisparrClient.RefreshCatalogueAsync), host.Client.Verbs);
        Assert.Equal(outcome, Assert.Single(progress.Units).Outcome);
    }

    // The whole ordered call log is asserted rather than a count of one verb, so a request added
    // anywhere in the sequence fails here.
    [Fact]
    public async Task AOneEntityBatchReadsTheEntityTwiceAndNoMore()
    {
        await using var host = await MonitorHost.CreateAsync();
        host.Client.Answering(nameof(RecordingWhisparrClient.ReadHardlinkSettingAsync), RecordingWhisparrClient.Json(200, "{}"));
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(404, NotHeld),
            RecordingWhisparrClient.Json(200, HeldMonitored));
        var studio = await host.SeedIdentifiedStudioAsync();

        await host.PostBulkAsync(Studios, "monitor", studio);
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        Assert.Equal(
            [
                nameof(IWhisparrClient.ReadMetadataSourceAsync),
                nameof(IWhisparrClient.ReadStudioAsync),
                nameof(IWhisparrClient.ReadQualityProfilesAsync),
                nameof(IWhisparrClient.ReadRootFoldersAsync),
                nameof(IWhisparrClient.AddMonitoredStudioAsync),
                nameof(IWhisparrClient.ReadStudioAsync),
                nameof(IWhisparrClient.ReadHardlinkSettingAsync),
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
