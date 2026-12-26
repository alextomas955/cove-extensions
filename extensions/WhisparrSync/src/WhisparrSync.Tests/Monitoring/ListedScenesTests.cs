using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// Whisparr applies a studio's flag to the scenes it adds from then on. So a studio monitored for all
// scenes has the ones Whisparr lists already monitored one by one, in the job that links its files.
public sealed class ListedScenesTests
{
    private const string OtherStudio = "11111111-1111-4111-8111-111111111112";

    // The page and the selection ask through different routes. A studio added to track its list wants
    // no new scene, one with a date wants the newer ones, and one at all scenes can have been left part
    // way by an earlier job.
    [Theory]
    [InlineData("monitor", false, null)]
    [InlineData("scope", true, "2024-01-01")]
    [InlineData("scope", true, null)]
    [InlineData("bulk", false, null)]
    [InlineData("bulk", true, "2024-01-01")]
    [InlineData("bulk", true, null)]
    [InlineData("bulk", true, null, false)]
    public async Task AskingForAllScenesMonitorsTheOnesWhisparrListsAlready(
        string press, bool wantsNew, string? date, bool hasMetadataServer = true)
    {
        await using var host = await StartAsync();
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

    [Fact]
    public async Task AskingForNewReleasesOfAMonitoredStudioStartsNoJob()
    {
        await using var host = await StartAsync();
        await StudioAsync(host, ExampleLibrary.Studio, "a");

        await host.PostAsync<EntityMonitoringView>("entity/studio/1/scope", new { scope = "futureScenes" });

        Assert.Empty(host.Jobs.Enqueued);
    }

    // The studios were monitored, so a line that says nothing was would be false about them.
    [Theory]
    [InlineData(true, "2 studios", " No scenes were monitored. 1 scene already monitored.")]
    [InlineData(false, "1 studio", "")]
    public async Task ASelectionWithNoSceneLeftToMonitorSaysSoAboutTheScenesAlone(
        bool listsAScene, string studios, string scenes)
    {
        await using var host = await StartAsync();
        await StudioAsync(host, OtherStudio);
        if (listsAScene)
        {
            await StudioAsync(host, ExampleLibrary.Studio);
            Holds(host, ExampleLibrary.Studio, "a", monitored: true);
        }

        var progress = await RunAsync(host, "bulk", listsAScene ? [1, 2] : [1]);

        Assert.Equal(
            $"Nothing was monitored. {studios} already monitored. 0 imported by Whisparr.{scenes}",
            Assert.Single(progress.Summaries));
    }

    // Each studio of a selection has its unit closed by then, so only the job's own line says that it
    // stopped. The profiles are read for the scenes alone.
    [Theory]
    [InlineData("scope")]
    [InlineData("bulk")]
    public async Task AJobCancelledBeforeTheFirstSceneSaysThatItStopped(string press)
    {
        await using var host = await StartAsync();
        await StudioAsync(host, ExampleLibrary.Studio, "a");
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent
            => sent.Is(HttpMethod.Get, "qualityprofile") ? stopping.CancelAsync() : Task.CompletedTask;

        var progress = await RunAsync(host, press, [1], stopping);

        Assert.EndsWith(
            "0 imported by Whisparr. No scenes were monitored. The job was cancelled.",
            Assert.Single(progress.Summaries),
            StringComparison.Ordinal);
        Assert.Equal(JobStatus.Cancelled, host.Jobs.GetAllJobs().Single().Status);
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Method == HttpMethod.Patch);
    }

    [Fact]
    public async Task ASelectionWhoseWhisparrIsReplacedBeforeTheScenesSaysWhyNothingMoreWasSent()
    {
        await using var host = await StartAsync();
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

    // The studio whose list was not read still needs the press again, in whichever order they are.
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public async Task ASelectionSaysThatTheScenesOfOneStudioCouldNotBeRead(params int[] selected)
    {
        await using var host = await StartAsync();
        await StudioAsync(host, ExampleLibrary.Studio, "a", "b");
        await StudioAsync(host, OtherStudio, "c");
        host.Whisparr.Answering = sent => sent.Route == $"studio/{OtherStudio}/works"
            ? WhisparrDouble.Json(HttpStatusCode.InternalServerError, "{}")
            : null;

        var progress = await RunAsync(host, "bulk", selected);

        Assert.EndsWith(
            " 2 scenes monitored. Some scene lists could not be read.", progress.Summaries[^1], StringComparison.Ordinal);
        Assert.Equal(
            [JobUnitOutcome.Succeeded, JobUnitOutcome.Succeeded, JobUnitOutcome.Failed],
            progress.Units.Select(unit => unit.Outcome));
    }

    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await WhisparrSyncHost.StartAsync();
        await host.FinishSetupAsync();
        return host;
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
        var asked = press == "bulk"
            ? await host.Http.PostAsJsonAsync(
                host.Route("entities/bulk-monitor"),
                new { entityType = "studios", verb = "monitor", scope = "allScenes", entityIds = studios },
                TestContext.Current.CancellationToken)
            : await host.Http.PostAsJsonAsync(
                host.Route("entity/studio/1/" + press), new { scope = "allScenes" }, TestContext.Current.CancellationToken);
        asked.EnsureSuccessStatusCode();
        return await host.RunJobsAsync(stopping);
    }
}
