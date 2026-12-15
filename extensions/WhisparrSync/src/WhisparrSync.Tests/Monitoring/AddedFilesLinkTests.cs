using Cove.Core.Interfaces;
using Cove.Plugins;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// Driven through the scan hook the host calls, then the job it enqueued. The library root is spelled
// the same in Cove and on the instance, so where a scene is placed is the tree's own doing.
public sealed class AddedFilesLinkTests
{
    private const string CoveRoot = "/config/library";

    private const string SceneBefore = "7d1c2a4e-5b0f-4c55-9a3e-0e2f6a1b9c01";

    private const string SceneAfter = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    private const string HeldWithNoFile =
        """[{"id":31,"monitored":true,"hasFile":false,"path":"/config/library/elsewhere"}]""";

    private static readonly DateTimeOffset Mark = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task ScansEnqueueOneRunOnlyWhileTheSettingIsOn(bool on, int enqueued)
    {
        await using var host = await LinkingHost();
        if (on)
        {
            await MarkAsync(host, Mark);
        }

        await ScanAsync(host);
        await ScanAsync(host);

        Assert.Equal(
            enqueued,
            host.Jobs.Enqueued.Count(job =>
                job.Type == "ext:" + host.ExtensionId + ":link-added-files" && job.Exclusive));
    }

    [Fact]
    public async Task ARunLinksOnlyTheScenesWhoseFilesCoveAddedAfterTheMarkAndMovesTheMark()
    {
        await using var host = await LinkingHost();
        var before = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneBefore);
        await host.SeedSceneFileAsync(
            before, CoveRoot + "/blacked", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var after = await host.SeedSceneUnderIdentifiedStudioAsync(
            MonitorHost.StoredEndpoint, SceneAfter);
        await host.SeedSceneFileAsync(
            after, CoveRoot + "/vixen", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        await MarkAsync(host, Mark);

        var line = await RunAsync(host);

        Assert.Equal("1 given a folder of their own, 1 linked, 1 recorded by Whisparr, 0 refused.", line);
        Assert.Equal([SceneAfter], host.Client.SceneStatuses);
        Assert.Equal(
            new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero),
            (await host.Options.LoadAsync(TestCt)).LinkFilesAddedAfterUtc);
    }

    [Fact]
    public async Task ARunStopsAtItsPageLimitAndTheMarkStaysAtTheLastPageItRead()
    {
        await using var host = await LinkingHost();
        host.Extension.AddedFilesPageSize = 1;
        for (var minute = 1; minute <= 11; minute++)
        {
            var scene = await host.SeedSceneUnderIdentifiedStudioAsync(null, null);
            await host.SeedSceneFileAsync(
                scene,
                CoveRoot + "/vixen",
                new DateTime(2026, 3, 1, 0, minute, 0, DateTimeKind.Utc));
        }

        await MarkAsync(host, Mark);

        var line = await RunAsync(host);

        Assert.Equal(
            "Files whose scene carries no identifier in the metadata source Whisparr uses were not "
                + "handed to Whisparr. Cove added more files than one run takes. The rest are linked "
                + "after the next scan.",
            line);
        Assert.Equal(
            new DateTimeOffset(2026, 3, 1, 0, 10, 0, TimeSpan.Zero),
            (await host.Options.LoadAsync(TestCt)).LinkFilesAddedAfterUtc);
    }

    private static async Task MarkAsync(MonitorHost host, DateTimeOffset mark)
        => await host.Options.SaveAsync(
            await host.Options.LoadAsync(TestCt) with { LinkFilesAddedAfterUtc = mark },
            TestCt);

    private static Task ScanAsync(MonitorHost host)
        => host.Extension.ScanAsync(
            new ScanContext([], new NoProgress(), host.Services), TestCt);

    private static async Task<string> RunAsync(MonitorHost host)
    {
        await host.ShareTheLibraryMountAsync();
        await ScanAsync(host);
        Assert.Single(host.Jobs.Enqueued);

        var progress = new RecordingJobProgress();
        await host.Jobs.RunLastAsync(progress, TestCt);
        Assert.Empty(host.Client.UnexpectedCalls);

        return progress.Summaries[^1];
    }

    private static async Task<MonitorHost> LinkingHost()
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = CoveRoot }] });
        host.Client
            .AnsweringThatScenesAreHeldElsewhere()
            .Answering(
                nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
                RecordingWhisparrClient.Json(200, HeldWithNoFile));
        return host;
    }

    // The hook reports no progress of its own, so nothing reads what it was handed.
    private sealed class NoProgress : Cove.Plugins.IJobProgress
    {
        public void Report(double percent, string? message = null)
        {
        }
    }
}
