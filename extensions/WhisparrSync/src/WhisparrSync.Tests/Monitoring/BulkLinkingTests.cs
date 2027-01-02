using Cove.Core.Interfaces;
using WhisparrSync.Connection;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// The link step starts once every studio is monitored, so a studio that waits for its scenes holds
// no later one back.
public sealed class BulkLinkingTests
{
    private const string Second = "11111111-1111-4111-8111-111111111113";

    private const string SceneOfSecond = "33333333-3333-4333-8333-333333333333";

    private const string WebhookIsGone =
        "Whisparr Sync setup is not finished. Fix the Import webhook check in Settings → "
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
            "2 studios monitored, 1 skipped (no StashDB ID). 2 files linked, 2 performers now shown in Whisparr.",
            progress.Summaries[^1]);
        Assert.Equal(
            [WhisparrDouble.RootFolder + "/owned/scene.mp4", WhisparrDouble.RootFolder + "/second/scene.mp4"],
            host.Whisparr.SceneFiles.Select(file => file["path"]!.GetValue<string>()).Order());
    }

    [Fact]
    public async Task TheReasonOfARefusedStudioStandsBeforeTheLinkedFiles()
    {
        await using var host = await StartWithTwoStudiosAsync();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "studio")
            && sent.Json!["foreignId"]!.GetValue<string>() == Second
                ? WhisparrDouble.Error()
                : null;

        var progress = await host.RunSelectionAsync("monitor", [1, 2], "allScenes");

        Assert.Equal(
            "1 studio monitored, 1 refused by Whisparr. The reason is in Whisparr's System → Log Files. "
                + "1 file linked, 2 performers now shown in Whisparr.",
            progress.Summaries[^1]);
    }

    // Monitoring a long selection takes a while, and a setting can change under it. What was asked for
    // is still reported as done.
    [Theory]
    [InlineData("futureScenes", "2 studios monitored. No files were linked. " + WebhookIsGone)]
    [InlineData(
        "allScenes",
        "Nothing was monitored. 2 studios already monitored. No files were linked, and older scenes "
            + "may not be monitored. " + WebhookIsGone)]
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
        Assert.Empty(host.Whisparr.SceneFiles);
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
        Assert.Empty(host.Whisparr.SceneFiles);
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
    [InlineData("GET notification", 0, "2 studios monitored. No files were linked, and older scenes may not be monitored. The job was cancelled.")]
    [InlineData(
        "PUT performer/editor",
        1,
        "2 studios monitored. 1 file linked, then cancelled.")]
    [InlineData(
        "GET manualimport",
        1,
        "2 studios monitored. 1 file linked, 2 performers now shown in Whisparr, then cancelled.")]
    public async Task ACancelOnceEveryStudioIsMonitoredKeepsThatAndEveryFileLinkedBefore(
        string stopsAt, int files, string summary)
    {
        await using var host = await StartWithTwoStudiosAsync();
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.ToString() == stopsAt
                && host.Whisparr.Studios.Count == 2
                && host.Whisparr.SceneFiles.Count == files)
            {
                await stopping.CancelAsync();
            }
        };

        var progress = await host.RunSelectionAsync("monitor", [1, 2], "allScenes", stopping);

        Assert.Equal(summary, progress.Summaries[^1]);
        Assert.Equal(JobStatus.Cancelled, host.LastJob.Status);
        Assert.All(host.Whisparr.Studios, studio => Assert.True(studio["monitored"]!.GetValue<bool>()));
        Assert.Equal(files, host.Whisparr.SceneFiles.Count);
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
