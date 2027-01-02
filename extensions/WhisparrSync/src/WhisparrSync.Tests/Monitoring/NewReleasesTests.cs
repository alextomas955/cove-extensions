using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// Whisparr puts a scene older than a start date on its exclusion list, unless its settings name a tag
// for such scenes. It then adds the scene unmonitored.
public sealed class NewReleasesTests
{
    private const string NewScene = "11111111-1111-4111-8111-11111111111a";

    private const string OtherStudio = "11111111-1111-4111-8111-111111111112";

    private const string StudiosTag = "whisparrAlwaysExcludeStudiosAfterTag";

    private const string PerformersTag = "whisparrAlwaysExcludePerformersAfterTag";

    [Theory]
    [InlineData("studio", "page")]
    [InlineData("studio", "missing tab")]
    [InlineData("studio", "selection")]
    [InlineData("performer", "page")]
    [InlineData("performer", "missing tab")]
    [InlineData("performer", "selection")]
    public async Task OlderScenesAreAddedUnmonitoredAndNewOnesMonitored(string kind, string press)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.Knows(NewScene, ExampleLibrary.Studio, [ExampleLibrary.Performer], date: "2999-01-01");
        var settings = host.Whisparr.HostSettings.DeepClone();

        await PressAsync(host, kind, press);

        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync(kind)).Scope);
        Assert.Empty(host.Whisparr.Exclusions);
        Assert.Equal(
            [(ExampleLibrary.OwnedScene, false), (ExampleLibrary.OtherScene, false), (NewScene, true)],
            host.Whisparr.Scenes.Select(row => (row["foreignId"]!.GetValue<string>(), IsMonitored(row))));
        settings[StudiosTag] = "start-date";
        settings[PerformersTag] = "start-date";
        Assert.True(JsonNode.DeepEquals(settings, host.Whisparr.HostSettings));
    }

    [Theory]
    [InlineData("mine", "", "start-date")]
    [InlineData("mine", "theirs", "theirs")]
    public async Task ANameThatTheUserSetStays(string studios, string performers, string left)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        host.Whisparr.NamesStartDateTags(studios, performers);

        await host.PressEntityAsync("monitor", new { scope = "futureScenes" });

        Assert.Equal(
            (studios, left),
            (host.Whisparr.HostSettings[StudiosTag]!.GetValue<string>(),
                host.Whisparr.HostSettings[PerformersTag]!.GetValue<string>()));
        Assert.Equal(
            performers == left ? 0 : 1, host.Whisparr.Writes.Count(sent => sent.Is(HttpMethod.Put, "config/host")));
    }

    // Whisparr checks its whole settings on a write, so it can refuse one for a login that is not complete.
    [Theory]
    [InlineData("PUT", HttpStatusCode.BadRequest, false)]
    [InlineData("PUT", HttpStatusCode.BadRequest, true)]
    [InlineData("GET", HttpStatusCode.OK, false)]
    public async Task WithNoTagNameNoStartDateIsSet(string method, HttpStatusCode status, bool held)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held);
        host.Whisparr.Answering = sent => sent.ToString() == method + " config/host"
            ? WhisparrDouble.Json(status, "{}")
            : null;

        var view = await host.PressEntityAsync("monitor", new { scope = "futureScenes" }, "performer");

        Assert.Equal(RefusalKind.StartDateHasNoTag, view.Refusal.Kind);
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Route != "config/host");
        Assert.Empty(host.Jobs.Enqueued);
        var key = host.Whisparr.HostSettings["apiKey"]!.GetValue<string>();
        Assert.DoesNotContain(host.Log.Lines, line => line.Message.Contains(key, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASelectionFillsTheTagsInOnceAndSaysWhatToDoWhereItCannot()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        await host.AddStudioAsync(OtherStudio, monitored: false);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Put, "config/host")
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
            : null;

        var refused = await host.RunSelectionAsync("monitor", [1, 2], "futureScenes");

        Assert.Single(host.Whisparr.Writes);
        Assert.Equal(
            "Nothing was monitored. 2 studios not set to new releases. Monitor new releases needs two tag "
                + "names in Whisparr, and Cove could not fill them in. Enter them in Whisparr's Settings → General, under "
                + "\"Exclude Studio's after date Scenes Tag\" and \"Exclude Performer's after date Scenes Tag\", then try "
                + "again.",
            refused.Summaries[^1]);
        Assert.Equal(JobStatus.Failed, host.LastJob.Status);

        host.Whisparr.Answering = null;
        host.Whisparr.Forget();
        await host.RunSelectionAsync("monitor", [1, 2], "futureScenes");

        Assert.Single(host.Whisparr.Writes, sent => sent.Is(HttpMethod.Put, "config/host"));
        Assert.All(host.Whisparr.Studios, studio => Assert.NotNull(studio["afterDate"]));
    }

    [Fact]
    public async Task AllScenesAfterNewReleasesMonitorsTheOlderOnes()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        await PressAsync(host, "performer", "page");

        await host.PressEntityAsync("monitor", new { scope = "allScenes" }, "performer");
        await host.RunJobsAsync();

        Assert.Equal(MonitorScope.AllScenes, (await host.ReadEntityAsync("performer")).Scope);
        Assert.True(IsMonitored(host.Whisparr.SceneRow(ExampleLibrary.OtherScene)));
    }

    [Fact]
    public async Task NewReleasesAfterAllScenesLeavesTheOlderOnesMonitored()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);

        await PressAsync(host, "performer", "page");

        Assert.Equal(MonitorScope.FutureScenes, (await host.ReadEntityAsync("performer")).Scope);
        Assert.All(host.Whisparr.Scenes, scene => Assert.True(IsMonitored(scene)));
    }

    // The start date of a performer in the scene counts too. The Missing tab can have read the list while
    // Whisparr was still adding to it.
    [Fact]
    public async Task AllScenesOfANewStudioIncludeTheOnesThatAnotherStartDateLeftUnmonitored()
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        host.Whisparr.NamesStartDateTags("mine");
        host.Whisparr.HoldsPerformer(ExampleLibrary.Performer)["afterDate"] = "2026-01-01";
        await host.PressEntityAsync("monitor", new { scope = "allScenes" });
        var row = host.Whisparr.SceneRow(ExampleLibrary.OtherScene);
        Assert.False(IsMonitored(row));
        host.Whisparr.Scenes.Remove(row);
        await host.MissingPageAsync();
        host.Whisparr.Scenes.Add(row);

        await host.RunJobsAsync();

        Assert.True(IsMonitored(row));
    }

    // An unmonitored entity keeps the date that it had, and Whisparr goes by that date as soon as it is
    // monitored again.
    [Theory]
    [InlineData("studio", "page")]
    [InlineData("performer", "page")]
    [InlineData("performer", "selection")]
    public async Task ANewStartDateIsSetWhereTheEntityWasNotMonitoredAndHasAnOldOne(string kind, string press)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        var entity = kind == "studio"
            ? host.Whisparr.HoldsStudio(ExampleLibrary.Studio, monitored: false)
            : host.Whisparr.HoldsPerformer(ExampleLibrary.Performer, monitored: false);
        entity["afterDate"] = "2019-01-01";

        await PressAsync(host, kind, press);

        Assert.Equal(DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), entity["afterDate"]!.GetValue<string>());
        Assert.NotEmpty(host.Whisparr.Scenes);
        Assert.All(host.Whisparr.Scenes, scene => Assert.False(IsMonitored(scene)));
    }

    // Whisparr takes the add and says in its answer that the scene is not monitored. Its own refresh of
    // the new scene can then save an older copy of it. The refresh is running, or begins before or after
    // the scene is monitored.
    [Theory]
    [InlineData("card", 0)]
    [InlineData("card", 1)]
    [InlineData("card", 2)]
    [InlineData("selection", 0)]
    [InlineData("selection", 1)]
    [InlineData("selection", 2)]
    [InlineData("library sync", 0)]
    [InlineData("library sync", 1)]
    [InlineData("library sync", 2)]
    public async Task ASceneOlderThanAStartDateIsMonitoredWhereThatWasAskedFor(string press, int readsBefore)
    {
        await using var host = await StartWithAStartDateAsync();
        host.Whisparr.NamesPerformersInFolders();
        host.Whisparr.ReadsBeforeARefreshBegins = readsBefore;

        switch (press)
        {
            case "card":
                Assert.Equal(WhisparrEntityState.Monitored, (await MonitorCardAsync(host)).State);
                break;
            case "selection":
                await MonitorSelectionAsync(host, ExampleLibrary.OtherScene);
                break;
            default:
                await host.Library.SceneAsync(ExampleLibrary.OtherScene);
                await host.SyncLibraryAsync(alsoMonitor: true);
                break;
        }

        host.Whisparr.FinishRefreshes();
        var folder = host.Whisparr.SceneRow(ExampleLibrary.OtherScene)["path"]!.GetValue<string>();
        Assert.EndsWith("Example Performer", folder, StringComparison.Ordinal);
        Assert.All(host.Whisparr.Scenes, scene => Assert.True(IsMonitored(scene)));
    }

    [Fact]
    public async Task ASelectionWaitsForAllItsNewScenesAtOnce()
    {
        await using var host = await StartWithAStartDateAsync();
        host.Whisparr.NamesPerformersInFolders();
        host.Whisparr.Knows(NewScene, ExampleLibrary.Studio);

        var ran = await MonitorSelectionAsync(host, ExampleLibrary.OwnedScene, ExampleLibrary.OtherScene, NewScene);

        host.Whisparr.FinishRefreshes();
        Assert.Equal("3 scenes monitored.", ran.Summaries[^1]);
        Assert.Single(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "command"));
        Assert.Equal(3, host.Whisparr.Scenes.Count(IsMonitored));
        Assert.All(ran.Units, unit => Assert.Equal((JobUnitOutcome.Succeeded, true), (unit.Outcome, unit.Disposed)));
    }

    [Fact]
    public async Task ASceneThatWhisparrAddedMonitoredIsNotWaitedFor()
    {
        await using var host = await StartWithAStartDateAsync();
        host.Whisparr.Knows(ExampleLibrary.OtherScene, ExampleLibrary.Studio, date: "2999-01-01");

        Assert.Equal(WhisparrEntityState.Monitored, (await MonitorCardAsync(host)).State);

        Assert.Equal(["POST movie"], host.Whisparr.Writes.Select(sent => sent.ToString()));
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Is(HttpMethod.Get, "command"));
    }

    // The refresh that does not end can still save its older copy.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASceneThatCanBeUnmonitoredAgainIsNotReportedAsMonitored(bool listIsRead)
    {
        await using var host = await StartWithAStartDateAsync(new WakesAtOnce());
        Func<HttpResponseMessage> list = listIsRead
            ? () => WhisparrDouble.Json(HttpStatusCode.OK, StartedRefreshes(host))
            : WhisparrDouble.Error;
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "command") ? list() : null;

        Assert.Equal(RefusalKind.InstanceDidNotReportTheChange, (await MonitorCardAsync(host)).Refusal.Kind);

        host.Whisparr.Scenes.Clear();
        var ran = await MonitorSelectionAsync(host, ExampleLibrary.OtherScene);

        Assert.Equal("0 scenes monitored, 1 not confirmed by Whisparr.", ran.Summaries[^1]);
        Assert.Equal(JobStatus.Failed, host.LastJob.Status);
    }

    [Fact]
    public async Task ACancelledSelectionSaysWhichNewScenesAreNotMonitored()
    {
        await using var host = await StartWithAStartDateAsync();
        using var stopping = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Get, "command") ? stopping.CancelAsync() : Task.CompletedTask;

        var ran = await MonitorSelectionAsync(host, stopping, ExampleLibrary.OwnedScene, ExampleLibrary.OtherScene);

        Assert.Equal(
            "0 scenes monitored, 2 not confirmed by Whisparr, then cancelled.", ran.Summaries[^1]);
    }

    [Fact]
    public async Task ASceneIsMonitoredAlsoWhereTheUserLeavesThePageDuringTheWait()
    {
        await using var host = await StartWithAStartDateAsync();
        host.Whisparr.NamesPerformersInFolders();
        using var left = new CancellationTokenSource();
        host.Whisparr.Arriving = sent => sent.Is(HttpMethod.Get, "command") ? left.CancelAsync() : Task.CompletedTask;

        await host.RunRouteAsync(
            "{providerSceneId}/monitor",
            new { kind = "studio", coveId = "1", providerSceneId = ExampleLibrary.OtherScene },
            new { },
            left.Token);

        host.Whisparr.FinishRefreshes();
        Assert.True(IsMonitored(Assert.Single(host.Whisparr.Scenes)));
    }

    [Fact]
    public async Task ASceneThatWhisparrAddedAndWouldNotMonitorIsNotReportedAsMonitored()
    {
        await using var host = await StartWithAStartDateAsync();
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Patch ? WhisparrDouble.Error() : null;

        Assert.Equal(RefusalKind.InstanceRefused, (await MonitorCardAsync(host)).Refusal.Kind);
    }

    private static string StartedRefreshes(WhisparrSyncHost host)
        => new JsonArray([.. host.Whisparr.Commands.Select(command =>
        {
            var row = command.DeepClone();
            row["status"] = "started";
            return row;
        })]).ToJsonString();

    private static Task<RecordingJobProgress> MonitorSelectionAsync(WhisparrSyncHost host, params string[] scenes)
        => MonitorSelectionAsync(host, stopping: null, scenes);

    private static async Task<RecordingJobProgress> MonitorSelectionAsync(
        WhisparrSyncHost host, CancellationTokenSource? stopping, params string[] scenes)
    {
        await host.PostAsync<JsonObject>(
            "entity/studio/1/missing/bulk-monitor", new { providerSceneIds = scenes, verb = "monitor" });
        return await host.RunJobsAsync(stopping);
    }

    private static async Task<WhisparrSyncHost> StartWithAStartDateAsync(TimeProvider? clock = null)
    {
        var host = await WhisparrSyncHost.StartReadyAsync(held: false, clock: clock);
        host.Whisparr.NamesStartDateTags("mine");
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio)["afterDate"] = "2026-01-01";
        return host;
    }

    private static Task<MissingSceneActionResult> MonitorCardAsync(WhisparrSyncHost host)
        => host.PostAsync<MissingSceneActionResult>($"entity/studio/1/missing/{ExampleLibrary.OtherScene}/monitor");

    private static async Task PressAsync(WhisparrSyncHost host, string kind, string press)
    {
        switch (press)
        {
            case "page":
                await host.PressEntityAsync("monitor", new { scope = "futureScenes" }, kind);
                break;
            case "missing tab":
                await host.PostAsync<MissingTrackResult>(
                    $"entity/{kind}/1/missing/track", new { mode = "monitorNewReleases" });
                break;
            default:
                await host.PostAsync<JobEnqueued>(
                    "entities/bulk-monitor",
                    new { entityType = kind + "s", verb = "monitor", scope = "futureScenes", entityIds = new[] { 1 } });
                break;
        }

        await host.RunJobsAsync();
    }

    private static bool IsMonitored(JsonObject scene) => scene["monitored"]!.GetValue<bool>();
}
