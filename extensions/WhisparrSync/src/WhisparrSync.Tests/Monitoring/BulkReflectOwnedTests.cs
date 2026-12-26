using Cove.Core.Interfaces;
using WhisparrSync.Connection;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// The link step of a selection. It starts once every studio is monitored, so a studio that waits for
// its scenes holds no later one back.
public sealed class BulkReflectOwnedTests
{
    private const string Second = "11111111-1111-4111-8111-111111111113";

    private const string SceneOfSecond = "33333333-3333-4333-8333-333333333333";

    private const string WebhookIsGone =
        "Whisparr Sync setup is not finished. The Import webhook check failed. Finish the setup in Settings → "
            + "Extensions → Whisparr Sync.";

    [Fact]
    public async Task EachStudioThatIsMonitoredGetsTheFilesOfItsOwnScenesLinked()
    {
        await using var host = await StartWithTwoStudiosAsync();
        var library = host.LibraryFolder;
        var unnamed = await host.Library.StudioAsync();
        await host.AddFileAsync(
            library + "/unnamed/scene.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene, unnamed));

        var progress = await host.RunSelectionAsync("monitor", [1, unnamed, 2], "allScenes");

        Assert.Equal(
            "2 studios monitored, 1 skipped. 2 folders created, 2 files linked, 2 imported by Whisparr, 2 performers "
                + "listed in Whisparr.",
            progress.Summaries[^1]);
        var links = WhisparrSyncHost.LinksIn(library);
        Assert.Equal(2, links.Count);
        Assert.Single(links, link => WhisparrSyncHost.IsOneFile(library + "/owned/scene.mp4", link));
        Assert.Single(links, link => WhisparrSyncHost.IsOneFile(library + "/second/scene.mp4", link));
    }

    // Monitoring a long selection takes a while, and a setting can change under it. What was asked for
    // is still reported as done.
    [Theory]
    [InlineData("futureScenes", "2 studios monitored. No files were linked. " + WebhookIsGone)]
    [InlineData(
        "allScenes",
        "Nothing was monitored. 2 studios already monitored. No files were linked and the older scenes were not "
            + "monitored. " + WebhookIsGone)]
    public async Task ASetupThatIsUndoneByTheLinkStepLeavesTheFilesAloneAndSaysSo(string scope, string summary)
    {
        await using var host = await StartWithTwoStudiosAsync();
        if (scope == "allScenes")
        {
            host.Whisparr.HoldsStudio(ExampleLibrary.Studio);
            host.Whisparr.HoldsStudio(Second);
        }

        host.Whisparr.Arriving = sent =>
        {
            if (sent.Is(HttpMethod.Get, "studio/" + Second))
            {
                host.Whisparr.Notifications.Clear();
            }

            return Task.CompletedTask;
        };

        var progress = await host.RunSelectionAsync("monitor", [1, 2], scope);

        Assert.Equal(summary, progress.Summaries[^1]);
        Assert.Equal(
            [JobUnitOutcome.Succeeded, JobUnitOutcome.Succeeded, JobUnitOutcome.Failed],
            progress.Units.Select(unit => unit.Outcome));
        Assert.Empty(WhisparrSyncHost.LinksIn(host.LibraryFolder));
    }

    // A job can wait behind a long one, so what the route checked may be gone when it starts.
    [Theory]
    [InlineData("monitor")]
    [InlineData("unmonitor")]
    [InlineData("searchAllMonitored")]
    public async Task ASetupThatIsUndoneBeforeTheJobStartsChangesNothing(string verb)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: verb != "monitor");
        host.Whisparr.Notifications.Clear();

        var progress = await host.RunSelectionAsync(verb, [1]);

        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal("Nothing was changed. " + WebhookIsGone, progress.Summaries[^1]);
        Assert.Equal(
            (JobStatus.Failed, progress.Summaries[^1]),
            (host.Jobs.GetAllJobs()[^1].Status, host.Jobs.GetAllJobs()[^1].Error));
    }

    [Fact]
    public async Task AConnectionThatWasChangedByTheLinkStepLeavesTheFilesAlone()
    {
        await using var host = await StartWithTwoStudiosAsync();
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Get, "studio/" + Second)
            ? host.MoveConnectionAsync("http://whisparr:7000")
            : Task.CompletedTask;

        var progress = await host.RunSelectionAsync("monitor", [1, 2]);

        Assert.Equal(
            "2 studios monitored. No files were linked. " + ConnectionChangedException.Reason, progress.Summaries[^1]);
        Assert.Empty(WhisparrSyncHost.LinksIn(host.LibraryFolder));
    }

    // The settings page asks for the path of the folder from what the job recorded.
    [Fact]
    public async Task ALibraryFolderWhisparrDoesNotSeeIsRecordedForTheSettings()
    {
        await using var host = await StartWithTwoStudiosAsync();
        var folder = host.AddLibraryFolder("/not/a/root/folder");
        host.Whisparr.Knows(ExampleLibrary.OtherScene, ExampleLibrary.Studio);
        await host.AddFileAsync(
            folder + "/unseen/unseen.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene, studioId: 1));

        await host.RunSelectionAsync("monitor", [1, 2], "allScenes");

        Assert.Equal(
            folder, Assert.Single((await host.StoredOptionsAsync()).InstanceSettings.OutboundRefusals).Root);
    }

    // The second count is a cancel at the last requests of the first studio, before the second is begun.
    [Theory]
    [InlineData("GET notification", 0, "2 studios monitored. No files were linked. The job was cancelled.")]
    [InlineData(
        "PUT performer/editor",
        1,
        "2 studios monitored. 1 folder created, 1 file linked, 1 imported by Whisparr, then cancelled.")]
    [InlineData(
        "GET manualimport",
        2,
        "2 studios monitored. 2 folders created, 2 files linked, 1 imported by Whisparr, 2 performers listed in Whisparr, then cancelled.")]
    public async Task ACancelOnceEveryStudioIsMonitoredKeepsThatAndEveryLinkMadeBefore(
        string stopsAt, int links, string summary)
    {
        await using var host = await StartWithTwoStudiosAsync();
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.ToString() == stopsAt
                && host.Whisparr.Studios.Count == 2
                && WhisparrSyncHost.LinksIn(host.LibraryFolder).Count == links)
            {
                await stopping.CancelAsync();
            }
        };

        var progress = await host.RunSelectionAsync("monitor", [1, 2], "allScenes", stopping);

        Assert.Equal(summary, progress.Summaries[^1]);
        Assert.Equal(JobStatus.Cancelled, host.Jobs.GetAllJobs()[^1].Status);
        Assert.All(host.Whisparr.Studios, studio => Assert.True(studio["monitored"]!.GetValue<bool>()));
        Assert.Equal(links, WhisparrSyncHost.LinksIn(host.LibraryFolder).Count);
    }

    private static async Task<WhisparrSyncHost> StartWithTwoStudiosAsync()
    {
        var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        var second = await host.AddStudioAsync(Second);
        host.Whisparr.Knows(SceneOfSecond, Second);
        await host.AddFileAsync(
            host.LibraryFolder + "/second/scene.mp4", await host.Library.SceneAsync(SceneOfSecond, second));
        return host;
    }
}
