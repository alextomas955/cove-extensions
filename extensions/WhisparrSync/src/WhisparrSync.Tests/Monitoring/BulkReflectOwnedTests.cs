using System.Globalization;
using Cove.Core.Interfaces;
using WhisparrSync.Connection;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

public sealed class BulkReflectOwnedTests
{
    private const string Studios = "studios";

    [Fact]
    public async Task AThreeStudioSelectionLinksEachStudiosOwnScenesAndReportsTheLinkWorkApart()
    {
        await using var host = await LinkingHost();
        var seeded = await SeedAsync(host, 3);
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "monitor", seeded.Ids);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(seeded.Scenes, host.Client.SceneStatuses);
        Assert.Equal(
            "3 studios monitored. 3 folders created, 3 files linked, 3 imported by Whisparr.",
            Assert.Single(progress.Summaries));
        Assert.All(progress.Units, unit => Assert.Equal(JobUnitOutcome.Succeeded, unit.Outcome));
    }

    // The setup is read again when the link step starts, because monitoring the selection can take
    // long enough for a setting to change. A link step it stops is a step the caller did not ask
    // for, so the monitor the caller did ask for still reports as applied and the link step reports
    // on its own.
    [Fact]
    public async Task WithSetupIncompleteAtTheLinkStepEveryEntityReportsItsMonitorAndTheLinkStepReportsAFailure()
    {
        await using var host = await LinkingHost();
        var seeded = await SeedAsync(host, 3);
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "monitor", seeded.Ids);
        host.ChangeSetupAfterTheRunStarts(MonitorHost.NotReady);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Empty(host.Client.SceneStatuses);
        Assert.DoesNotContain(
            host.Client.Verbs, verb => verb == nameof(IWhisparrClient.AttachOwnedFilesAsync));
        Assert.Equal(
            [
                JobUnitOutcome.Succeeded, JobUnitOutcome.Succeeded, JobUnitOutcome.Succeeded,
                JobUnitOutcome.Failed,
            ],
            progress.Units.Select(unit => unit.Outcome));
        Assert.Equal(
            "3 studios monitored. No files were linked. Whisparr Sync setup is not "
                + "finished. The Import webhook check failed. Finish the setup in Settings → Extensions → "
                + "Whisparr Sync.",
            Assert.Single(progress.Summaries));
    }

    [Fact]
    public async Task WithSetupIncompleteAtTheLinkStepAnAllScenesBatchSaysTheOlderScenesWereNotMonitored()
    {
        await using var host = await LinkingHost();
        var seeded = await SeedAsync(host, 1);
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(200, MonitorHost.AddedStudioAtAllScenes));
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(
            $$"""{"entityType":"studios","verb":"monitor","scope":"allScenes","entityIds":[{{seeded.Ids[0]}}]}""");
        host.ChangeSetupAfterTheRunStarts(MonitorHost.NotReady);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(
            "Nothing was monitored. 1 studio already monitored. No files were linked and the older scenes were not monitored. "
                + "Whisparr Sync setup is not finished. The Import webhook check failed. Finish the setup "
                + "in Settings → Extensions → Whisparr Sync.",
            Assert.Single(progress.Summaries));
    }

    // A batch can wait behind a long job, so the setup the route checked may have changed before the
    // batch sends its first request.
    [Theory]
    [InlineData("monitor")]
    [InlineData("unmonitor")]
    [InlineData("searchAllMonitored")]
    public async Task ABatchWhoseSetupIsIncompleteWhenItStartsSendsNothingAndFailsSayingWhy(string verb)
    {
        await using var host = await LinkingHost();
        var seeded = await SeedAsync(host, 2);
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, verb, seeded.Ids);
        host.Setup = MonitorHost.NotReady;
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.RunEnqueuedBatchAsync(progress));

        Assert.Empty(host.Client.Verbs);
        Assert.Equal(
            "Nothing was changed. Whisparr Sync setup is not finished. The Import webhook "
                + "check failed. Finish the setup in Settings → Extensions → Whisparr Sync.",
            Assert.Single(progress.Summaries));
        Assert.Equal(progress.Summaries[^1], failure.Message);
    }

    [Fact]
    public async Task WithTheConnectionMovedByTheLinkStepNothingIsLinked()
    {
        await using var host = await LinkingHost();
        var seeded = await SeedAsync(host, 2);
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "monitor", seeded.Ids);
        host.ChangeSetupAfterTheRunStarts(address: "http://after-the-save:6969");
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Empty(host.Client.SceneStatuses);
        Assert.Equal(
            "2 studios monitored. No files were linked. " + ConnectionChangedException.Reason,
            Assert.Single(progress.Summaries));
    }

    [Fact]
    public async Task AnEntityWhoseMonitorWasRefusedHasNoLinkStepRunForIt()
    {
        await using var host = await LinkingHost();
        var seeded = await SeedAsync(host, 1);
        var unidentified = await host.SeedStudioAsync(null, null);
        await host.SeedStudioFileAsync(unidentified, "/config/library/unidentified");

        await host.PostBulkAsync(Studios, "monitor", [.. seeded.Ids, unidentified]);
        await host.RunEnqueuedBatchAsync(new RecordingJobProgress());

        Assert.Equal(seeded.Scenes, host.Client.SceneStatuses);
    }

    [Fact]
    public async Task AnUnmonitorSelectionRunsNoLinkStepOfAnyKindAndItsSummaryNamesNoLinkWork()
    {
        await using var host = await LinkingHost();
        host.Client.Answering(nameof(RecordingWhisparrClient.SetStudioMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
        var seeded = await SeedAsync(host, 2);
        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            RecordingWhisparrClient.Json(200, MonitorHost.AddedStudio));
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "unmonitor", seeded.Ids);
        var readingsBeforeTheRun = host.SetupReadings;
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(readingsBeforeTheRun + 1, host.SetupReadings);
        Assert.DoesNotContain(
            host.Client.Verbs,
            verb => verb
                is nameof(IWhisparrClient.ReadSceneByRemoteIdAsync)
                or nameof(IWhisparrClient.AttachOwnedFilesAsync));
        Assert.Equal("2 studios unmonitored.", Assert.Single(progress.Summaries));
    }

    // Linking starts once every entity is monitored, so an entity waiting on its catalogue read
    // holds no later entity off the instance. Files already linked are on the instance and there
    // is nothing to undo.
    [Fact]
    public async Task AStopWhileLinkingKeepsEveryMonitorAndWhatItLinkedAndLinksNoLaterEntity()
    {
        await using var host = await LinkingHost();
        host.Client.AnsweringCatalogueReads(false, true);
        var seeded = await SeedAsync(host, 3);
        var kept = new RecordingJobProgress();
        using var stopping = new CancellationTokenSource();

        await host.PostBulkAsync(Studios, "monitor", seeded.Ids);

        // The run rethrows after writing its summary, so the host classifies it as cancelled rather
        // than completed while the reader is still told what it managed to do.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Jobs.RunLastAsync(new StoppingWhileWaiting(kept, stopping), stopping.Token));

        Assert.Equal(
            [JobUnitOutcome.Succeeded, JobUnitOutcome.Succeeded, JobUnitOutcome.Succeeded],
            kept.Units.Select(unit => unit.Outcome));
        Assert.Equal([seeded.Scenes[0]], host.Client.SceneStatuses);
        Assert.Equal(
            "3 studios monitored. 1 folder created, 1 file linked, 1 imported by Whisparr, "
                + "then cancelled.",
            kept.Summaries[^1]);
    }

    [Fact]
    public async Task AStopBetweenTheMonitoringAndTheLinkingSaysThatNoFilesWereLinked()
    {
        await using var host = await LinkingHost();
        var seeded = await SeedAsync(host, 2);
        using var stopping = new CancellationTokenSource();
        await host.PostBulkAsync(Studios, "monitor", seeded.Ids);
        var progress = new RecordingJobProgress();
        host.OnSetupReading = () =>
        {
            if (progress.Units.Count == 2)
            {
                stopping.Cancel();
                stopping.Token.ThrowIfCancellationRequested();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Jobs.RunLastAsync(progress, stopping.Token));

        Assert.Equal(
            "2 studios monitored. No files were linked. The job was cancelled.", progress.Summaries[^1]);
    }

    [Fact]
    public async Task AStopWhileMonitoringLinksNothingAndReachesNoLaterEntity()
    {
        await using var host = await LinkingHost();
        var seeded = await SeedAsync(host, 3);
        var kept = new RecordingJobProgress();
        using var stopping = new CancellationTokenSource();

        await host.PostBulkAsync(Studios, "monitor", seeded.Ids);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Jobs.RunLastAsync(
                new StoppingWhenUnitStarts(kept, Unit(seeded.Ids[1]), stopping), stopping.Token));

        Assert.Equal(
            [JobUnitOutcome.Succeeded, null], kept.Units.Select(unit => unit.Outcome));
        Assert.Empty(host.Client.SceneStatuses);
        Assert.Equal("1 studio monitored, then cancelled.", Assert.Single(kept.Summaries));
    }

    private static async Task<MonitorHost> LinkingHost()
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = "/config/library" }] });
        host.Client
            .AnsweringThatScenesAreHeldElsewhere();
        return host;
    }

    // Each studio with one identified scene of its own, in a folder of its own. Whisparr holds none
    // of them until it is asked to monitor it.
    private static async Task<(int[] Ids, string[] Scenes)> SeedAsync(MonitorHost host, int count)
    {
        var ids = new List<int>(count);
        var scenes = new List<string>(count);

        for (var seeded = 0; seeded < count; seeded++)
        {
            var studio = await host.SeedStudioAsync(
                MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
            var scene = string.Create(
                CultureInfo.InvariantCulture, $"00000000-0000-4000-8000-{seeded:D12}");
            var videoId = await host.SeedStudioSceneAsync(studio, MonitorHost.StoredEndpoint, scene);
            await host.SeedSceneFileAsync(
                videoId, string.Create(CultureInfo.InvariantCulture, $"/config/library/studio-{seeded}"));
            ids.Add(studio);
            scenes.Add(scene);
        }

        host.Client.Answering(
            nameof(IWhisparrClient.ReadStudioAsync),
            [.. ids.SelectMany(_ => new[]
            {
                RecordingWhisparrClient.Json(404, ""),
                RecordingWhisparrClient.Json(200, MonitorHost.AddedStudio),
            })]);
        await host.ShareTheLibraryMountAsync();
        return ([.. ids], [.. scenes]);
    }

    private static string Unit(int coveId) => coveId.ToString(CultureInfo.InvariantCulture);

    // Stops the run at its first report, which is the report of a catalogue wait.
    private sealed class StoppingWhileWaiting(
        RecordingJobProgress kept, CancellationTokenSource stopping) : IJobProgress
    {
        public void Report(double progress, string? subTask = null)
        {
            kept.Report(progress, subTask);
            stopping.Cancel();
        }

        public void SetSummary(string summary) => kept.SetSummary(summary);

        public IJobUnit StartUnit(string unitId, string? label = null)
            => kept.StartUnit(unitId, label);
    }

    private sealed class StoppingWhenUnitStarts(
        RecordingJobProgress kept, string stopAt, CancellationTokenSource stopping) : IJobProgress
    {
        public void Report(double progress, string? subTask = null) => kept.Report(progress, subTask);

        public void SetSummary(string summary) => kept.SetSummary(summary);

        public IJobUnit StartUnit(string unitId, string? label = null)
        {
            if (string.Equals(unitId, stopAt, StringComparison.Ordinal))
            {
                stopping.Cancel();
            }

            return kept.StartUnit(unitId, label);
        }
    }
}
