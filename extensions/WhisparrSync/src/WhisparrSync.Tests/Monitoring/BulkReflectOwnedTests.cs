using System.Globalization;
using Cove.Core.Interfaces;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

public sealed class BulkReflectOwnedTests
{
    private const string Studios = "studios";

    // The hard-link setting belongs to the Whisparr instance, not to an entity, so the selection
    // reads it once.
    [Fact]
    public async Task AThreeStudioSelectionLinksEachStudiosOwnScenesReadsTheSettingOnceAndReportsTheLinkWorkApart()
    {
        await using var host = await LinkingHost();
        var seeded = await SeedAsync(host, 3);
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "monitor", seeded.Ids);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Equal(seeded.Scenes, host.Client.SceneStatuses);
        Assert.Single(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.ReadHardlinkSettingAsync));
        Assert.Equal(
            (1d, "3 applied, 0 refused. 3 given a folder of their own, 3 linked, 3 recorded by Whisparr, 0 refused."),
            Assert.Single(progress.Reports));
    }

    // A skipped link step is a condition of a step the caller did not ask for, so the monitor the
    // caller did ask for still reports as applied, and the summary names the step rather than
    // counting it as a refusal.
    [Fact]
    public async Task WithTheSettingOffNothingIsLinkedEveryUnitStillReportsItsMonitorAndTheSummaryNamesTheSkippedStep()
    {
        await using var host = await LinkingHost();
        host.Client.AnsweringThatLinkingWouldCopy();
        var seeded = await SeedAsync(host, 3);
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "monitor", seeded.Ids);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.Empty(host.Client.SceneStatuses);
        Assert.DoesNotContain(
            host.Client.Verbs, verb => verb == nameof(IWhisparrClient.AttachOwnedFilesAsync));
        Assert.Equal(
            [JobUnitOutcome.Succeeded, JobUnitOutcome.Succeeded, JobUnitOutcome.Succeeded],
            progress.Units.Select(unit => unit.Outcome));
        Assert.Equal(
            (1d, "3 applied, 0 refused. No files were handed to Whisparr: its hard-link setting is off."),
            Assert.Single(progress.Reports));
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
        var progress = new RecordingJobProgress();

        await host.PostBulkAsync(Studios, "unmonitor", seeded.Ids);
        await host.RunEnqueuedBatchAsync(progress);

        Assert.DoesNotContain(
            host.Client.Verbs,
            verb => verb
                is nameof(IWhisparrClient.ReadHardlinkSettingAsync)
                or nameof(IWhisparrClient.ReadSceneByRemoteIdAsync)
                or nameof(IWhisparrClient.AttachOwnedFilesAsync));
        Assert.Equal((1d, "2 applied, 0 refused."), Assert.Single(progress.Reports));
    }

    // Files already linked are on the instance and there is nothing to undo.
    [Fact]
    public async Task AStoppedSelectionKeepsWhatItLinkedAndReachesNoLaterEntity()
    {
        await using var host = await LinkingHost();
        var seeded = await SeedAsync(host, 3);
        var kept = new RecordingJobProgress();
        using var stopping = new CancellationTokenSource();

        await host.PostBulkAsync(Studios, "monitor", seeded.Ids);

        // The run rethrows after writing its summary, so the host classifies it as cancelled rather
        // than completed while the reader is still told what it managed to do.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => host.Jobs.RunLastAsync(
                new StoppingWhenUnitStarts(kept, Unit(seeded.Ids[1]), stopping), stopping.Token));

        Assert.Contains(seeded.Scenes[0], host.Client.SceneStatuses);
        Assert.DoesNotContain(seeded.Scenes[2], host.Client.SceneStatuses);
        Assert.Contains(", then stopped", Assert.Single(kept.Reports).SubTask);
    }

    private static async Task<MonitorHost> LinkingHost()
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = "/config/library" }] });
        host.Client
            .AnsweringThatLinkingLinksInPlace()
            .AnsweringThatNamesAreLeftAlone()
            .AnsweringThatScenesAreHeldElsewhere();
        return host;
    }

    // Each studio with one identified scene of its own, in a folder of its own.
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

        await host.ShareTheLibraryMountAsync();
        return ([.. ids], [.. scenes]);
    }

    private static string Unit(int coveId) => coveId.ToString(CultureInfo.InvariantCulture);

    private sealed class StoppingWhenUnitStarts(
        RecordingJobProgress kept, string stopAt, CancellationTokenSource stopping) : IJobProgress
    {
        public void Report(double progress, string? subTask = null) => kept.Report(progress, subTask);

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
