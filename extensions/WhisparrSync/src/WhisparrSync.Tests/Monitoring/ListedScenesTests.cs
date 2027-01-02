using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using WhisparrSync.Connection;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// Whisparr applies a studio's flag to the scenes it adds from then on. So a studio monitored for all
// scenes has the ones Whisparr lists already monitored one by one, in the job that links its files.
public sealed class ListedScenesTests
{
    private const string OtherStudio = "11111111-1111-4111-8111-111111111112";

    // A studio added to track its list wants
    // no new scene, one with a date wants the newer ones, and one at all scenes can have been left part
    // way by an earlier job.
    [Theory]
    [InlineData("monitor", false, null)]
    [InlineData("monitor", true, "2024-01-01")]
    [InlineData("monitor", true, null)]
    [InlineData("bulk", false, null)]
    [InlineData("bulk", true, "2024-01-01")]
    [InlineData("bulk", true, null)]
    [InlineData("bulk", true, null, false)]
    public async Task AskingForAllScenesMonitorsTheOnesWhisparrListsAlready(
        string press, bool wantsNew, string? date, bool hasMetadataServer = true)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var studio = await StudioAsync(host, ExampleLibrary.Studio, "a", "b");
        studio["whisparrMonitorNewItems"] = wantsNew;
        studio["afterDate"] = date;
        await host.Library.SceneAsync("owned", studioId: 1);
        Holds(host, ExampleLibrary.Studio, "owned", monitored: false);
        if (!hasMetadataServer)
        {
            host.Configuration.Scraping.MetadataServers.Clear();
        }

        var progress = await RunAsync(host, press, [1]);

        Assert.EndsWith(" 2 scenes monitored.", Assert.Single(progress.Summaries), StringComparison.Ordinal);
        Assert.Equal([true, true, false], host.Whisparr.Scenes.Select(row => row["monitored"]!.GetValue<bool>()));
    }

    [Theory]
    [InlineData(true, "2 studios")]
    [InlineData(false, "1 studio")]
    public async Task ASelectionWithNoSceneLeftToMonitorSaysNothingOfTheScenes(bool listsAScene, string studios)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await StudioAsync(host, OtherStudio);
        if (listsAScene)
        {
            await StudioAsync(host, ExampleLibrary.Studio);
            Holds(host, ExampleLibrary.Studio, "a", monitored: true);
        }

        var progress = await RunAsync(host, "bulk", listsAScene ? [1, 2] : [1]);

        Assert.Equal(
            $"Nothing was monitored. {studios} already monitored. 0 files linked.",
            Assert.Single(progress.Summaries));
    }

    // Each studio of a selection has its unit closed by then, so only the job's own line says that it
    // stopped. The profiles are read for the scenes alone.
    [Theory]
    [InlineData("monitor")]
    [InlineData("bulk")]
    public async Task AJobCancelledBeforeTheFirstSceneSaysThatItStopped(string press)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await StudioAsync(host, ExampleLibrary.Studio, "a");
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent
            => sent.Is(HttpMethod.Get, "qualityprofile") ? stopping.CancelAsync() : Task.CompletedTask;

        var progress = await RunAsync(host, press, [1], stopping);

        Assert.EndsWith(
            "0 files linked. No scenes were monitored. The job was cancelled.",
            Assert.Single(progress.Summaries),
            StringComparison.Ordinal);
        Assert.Equal(JobStatus.Cancelled, host.Jobs.GetAllJobs().Single().Status);
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Method == HttpMethod.Patch);
    }

    [Fact]
    public async Task ASelectionWhoseWhisparrIsReplacedBeforeTheScenesSaysWhyNothingMoreWasSent()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await StudioAsync(host, ExampleLibrary.Studio, "a");
        host.Whisparr.Arriving = async sent =>
        {
            // The linking reads this list first, after the last check of the setup.
            if (sent.Route == $"studio/{ExampleLibrary.Studio}/works")
            {
                await host.MoveConnectionAsync("http://elsewhere:6969");
            }
        };

        var progress = await RunAsync(host, "bulk", [1]);

        var line = Assert.Single(progress.Summaries);
        Assert.StartsWith("Nothing was monitored. 1 studio already monitored.", line, StringComparison.Ordinal);
        Assert.EndsWith(" " + ConnectionChangedException.Reason, line, StringComparison.Ordinal);
        Assert.Equal([JobUnitOutcome.Succeeded, JobUnitOutcome.Failed], progress.Units.Select(unit => unit.Outcome));
        Assert.All(host.Whisparr.Requests, sent => Assert.NotEqual("elsewhere", sent.Address.Host));
    }

    [Fact]
    public async Task ASelectionStopsAtTheStudioWhoseScenesWhisparrStoppedAnsweringFor()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await StudioAsync(host, ExampleLibrary.Studio, "a", "b", "c", "d");
        await StudioAsync(host, OtherStudio, "e");
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch ? WhisparrDouble.Lost() : null;

        var progress = await RunAsync(host, "bulk", [1, 2]);

        Assert.Equal(3, host.Whisparr.Writes.Count(sent => sent.Method == HttpMethod.Patch));
        Assert.EndsWith(
            " 0 scenes monitored, 3 not confirmed by Whisparr, then Whisparr stopped answering. "
                + "Check that Whisparr is running.",
            progress.Summaries[^1],
            StringComparison.Ordinal);
        host.AssertFailed(
            "Whisparr stopped answering. Check that Whisparr is running, then run this again.");
    }

    [Fact]
    public async Task ASelectionCountsTheScenesOfAllItsStudiosTogether()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await StudioAsync(host, ExampleLibrary.Studio, "a");
        Holds(host, ExampleLibrary.Studio, "b", monitored: true);
        await StudioAsync(host, OtherStudio, "c");
        Holds(host, OtherStudio, "d", monitored: true);

        var progress = await RunAsync(host, "bulk", [1, 2]);

        Assert.EndsWith(" 2 scenes monitored, 2 already monitored.", progress.Summaries[^1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "refused by Whisparr")]
    [InlineData(false, "not confirmed by Whisparr")]
    public async Task ASelectionCountsTheScenesOfAllItsStudiosThatWhisparrDidNotTake(bool answers, string count)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await StudioAsync(host, ExampleLibrary.Studio, "a", "b");
        await StudioAsync(host, OtherStudio, "c", "d");
        var sent = 0;
        host.Whisparr.Answering = request =>
        {
            if (request.Method != HttpMethod.Patch || ++sent % 2 == 0)
            {
                return null;
            }

            return answers ? WhisparrDouble.Error() : WhisparrDouble.Lost();
        };

        var progress = await RunAsync(host, "bulk", [1, 2]);

        Assert.EndsWith($" 2 scenes monitored, 2 {count}.", progress.Summaries[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASelectionSaysOnceWhereTheReasonOfItsRefusalsIs()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await StudioAsync(host, ExampleLibrary.Studio, "a", "b");
        await host.Library.StudioAsync(OtherStudio);
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch || sent.Is(HttpMethod.Post, "studio")
            ? WhisparrDouble.Error()
            : null;

        var progress = await RunAsync(host, "bulk", [1, 2]);

        Assert.Equal(
            "Nothing was monitored. 1 studio already monitored, 1 refused by Whisparr. The reason is in Whisparr's "
                + "System → Log Files. 0 files linked. No scenes were monitored. Whisparr refused all 2 scenes.",
            progress.Summaries[^1]);
    }

    // The studio whose list was not read still needs the press again, in whichever order they are.
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public async Task ASelectionSaysThatTheScenesOfOneStudioCouldNotBeRead(params int[] selected)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await StudioAsync(host, ExampleLibrary.Studio, "a", "b");
        await StudioAsync(host, OtherStudio, "c");
        host.Whisparr.Answering = sent => sent.Route == $"studio/{OtherStudio}/works"
            ? WhisparrDouble.Error()
            : null;

        var progress = await RunAsync(host, "bulk", selected);

        Assert.EndsWith(
            " 2 scenes monitored. Some scene lists could not be read.", progress.Summaries[^1], StringComparison.Ordinal);
        Assert.Equal(
            [JobUnitOutcome.Succeeded, JobUnitOutcome.Succeeded, JobUnitOutcome.Failed],
            progress.Units.Select(unit => unit.Outcome));
    }

    // A studio of Cove that Whisparr monitors for all scenes, with these scenes unmonitored.
    private static async Task<JsonObject> StudioAsync(WhisparrSyncHost host, string foreignId, params string[] scenes)
    {
        await host.Library.StudioAsync(foreignId);
        var row = host.Whisparr.HoldsStudio(foreignId);
        foreach (var scene in scenes)
        {
            Holds(host, foreignId, scene, monitored: false);
        }

        return row;
    }

    private static void Holds(WhisparrSyncHost host, string studio, string scene, bool monitored)
        => host.Whisparr.Holds(host.Whisparr.Knows(scene, studio), monitored);

    private static async Task<RecordingJobProgress> RunAsync(
        WhisparrSyncHost host, string press, int[] studios, CancellationTokenSource? stopping = null)
    {
        if (press == "bulk")
        {
            return await host.RunSelectionAsync("monitor", studios, "allScenes", stopping);
        }

        await host.PressEntityAsync(press, new { scope = "allScenes" });
        return await host.RunJobsAsync(stopping);
    }
}
