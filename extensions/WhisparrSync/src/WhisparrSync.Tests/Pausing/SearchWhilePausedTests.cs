using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Core.Interfaces;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Pausing;

// Whisparr ends a search as successful also where it had no indexer to ask, so Cove would report a
// search that never took place.
public sealed class SearchWhilePausedTests
{
    [Theory]
    [InlineData("scene/1/search")]
    [InlineData("entity/studio/1/search-all-monitored")]
    [InlineData("entity/performer/1/search-all-monitored")]
    [InlineData("entity/studio/1/missing/" + ExampleLibrary.OtherScene + "/search")]
    public async Task APressIsRefusedForThePauseAndIsSentAgainAfterIt(string route)
    {
        await using var host = await StartPausedAsync();

        Assert.Equal("downloadsPaused", await RefusalOfAsync(host, route));
        Assert.Empty(host.Whisparr.Writes);

        await host.PostAsync<DownloadsPauseResult>("downloads/resume");
        host.Whisparr.Forget();
        Assert.Equal("none", await RefusalOfAsync(host, route));
        Assert.Single(host.Whisparr.Writes, sent => sent.Is(HttpMethod.Post, "command"));
    }

    // Resuming takes both permissions: one opens the settings, and the other one changes them.
    [Theory]
    [InlineData(true, Permissions.SystemSettingsWrite, Permissions.ExtensionsConfigure)]
    [InlineData(false, Permissions.SystemSettingsWrite)]
    [InlineData(false, Permissions.ExtensionsConfigure)]
    [InlineData(false)]
    public async Task OnlyAnAccountThatCanResumeTheDownloadsIsToldToDoIt(bool canResume, params string[] permissions)
    {
        await using var host = await StartPausedAsync();
        host.Caller = WhisparrSyncHost.CallerHolding(
            [Permissions.VideosRead, RoutePermissions.UseKey, .. permissions]);

        await host.PostAsync<JobEnqueued>(
            "scenes/batch", new { entityType = "video", verb = "search", coveIds = new[] { 1 } });
        await host.RunJobsAsync();

        host.AssertFailed(NothingWasSearched(canResume));
    }

    [Theory]
    [MemberData(nameof(Selections))]
    public async Task ASelectionIsRefusedBeforeAnythingIsReadForIt(string route, string body)
    {
        await using var host = await StartPausedAsync();

        await host.PostAsync<JobEnqueued>(route, JsonNode.Parse(body));
        var progress = await host.RunJobsAsync();

        var said = NothingWasSearched(canResume: true);
        host.AssertFailed(said);
        Assert.Equal(said, progress.Summaries[^1]);
        Assert.Empty(host.Whisparr.Writes);
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Route is "exclusions" or "movie/list" or "movie");
    }

    public static TheoryData<string, string> Selections() => new()
    {
        { "scenes/batch", """{"entityType":"video","verb":"search","coveIds":[1]}""" },
        { "scenes/batch", """{"entityType":"video","verb":"searchBetterFiles","coveIds":[1]}""" },
        {
            "entities/bulk-monitor",
            """{"entityType":"studios","verb":"searchAllMonitored","entityIds":[1]}"""
        },
        {
            "entity/studio/1/missing/bulk-monitor",
            $$"""{"verb":"search","providerSceneIds":["{{ExampleLibrary.OtherScene}}"]}"""
        },
    };

    [Fact]
    public async Task APauseBetweenTwoScenesOfARunningJobStopsTheSearchesThatAreLeft()
    {
        await using var host = await StartSearchableAsync();
        var second = await host.Library.SceneAsync(ExampleLibrary.OtherScene);
        PauseOnceAt(host, "POST command");

        await host.PostAsync<JobEnqueued>(
            "scenes/batch", new { entityType = "video", verb = "search", coveIds = new[] { 1, second } });
        var progress = await host.RunJobsAsync();

        Assert.Single(host.Whisparr.Writes, sent => sent.Is(HttpMethod.Post, "command"));
        Assert.Equal(
            [WhisparrSyncHost.Unit(1, JobUnitOutcome.Succeeded),
                WhisparrSyncHost.Unit(second, JobUnitOutcome.Skipped, RefusalKind.DownloadsPaused)],
            progress.Units);
        Assert.Equal(
            "Whisparr is searching for 1 scene. 1 skipped (downloads are paused).", progress.Summaries[^1]);
    }

    // Each of these reads before it sends its one command.
    [Theory]
    [InlineData("entities/bulk-monitor", """{"entityType":"studios","verb":"searchAllMonitored","entityIds":[1]}""", "GET studio/" + ExampleLibrary.Studio)]
    [InlineData("entity/studio/1/missing/bulk-monitor", $$"""{"verb":"search","providerSceneIds":["{{ExampleLibrary.OtherScene}}"]}""", "GET exclusions")]
    [InlineData("entity/studio/1/search-all-monitored", "{}", "GET studio/" + ExampleLibrary.Studio)]
    public async Task APauseWhileASearchStillReadsSendsNoSearch(string route, string body, string pausedAt)
    {
        await using var host = await StartSearchableAsync();
        var paused = PauseOnceAt(host, pausedAt);

        await host.PostAsync<JsonObject>(route, JsonNode.Parse(body));
        await host.RunJobsAsync();

        Assert.True(paused());
        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Is(HttpMethod.Post, "command"));
    }

    [Theory]
    [InlineData(true, Permissions.SystemSettingsWrite, Permissions.ExtensionsConfigure)]
    [InlineData(false, Permissions.SystemSettingsWrite)]
    public async Task AJobThatFindsThePauseAfterItsReadsSaysWhoCanResume(bool canResume, params string[] permissions)
    {
        await using var host = await StartSearchableAsync();
        var whoPauses = host.Caller;
        host.Caller = WhisparrSyncHost.CallerHolding(
            [Permissions.StudiosRead, Permissions.VideosRead, RoutePermissions.UseKey, .. permissions]);
        await host.PostAsync<JobEnqueued>(
            "entity/studio/1/missing/bulk-monitor",
            new { verb = "search", providerSceneIds = new[] { ExampleLibrary.OtherScene } });

        host.Caller = whoPauses;
        var paused = PauseOnceAt(host, "GET exclusions");
        await host.RunJobsAsync();

        Assert.True(paused());
        host.AssertFailed(NothingWasSearched(canResume));
    }

    // The user can go on to choose what downloads after the pause.
    [Fact]
    public async Task MonitoringStaysPossible()
    {
        await using var host = await StartPausedAsync(monitored: false);

        Assert.Equal("none", await RefusalOfAsync(host, "scene/1/monitor"));
        Assert.True((await host.PressEntityAsync("monitor", new { scope = "allScenes" })).Monitored);
        await host.PostAsync<JobEnqueued>(
            "scenes/batch", new { entityType = "video", verb = "unmonitor", coveIds = new[] { 1 } });
        await host.RunJobsAsync();

        Assert.Equal(JobStatus.Completed, host.LastJob.Status);
    }

    private static string NothingWasSearched(bool canResume)
        => "Nothing was searched, because downloads are paused. " + (canResume
            ? "Resume them in Settings → Extensions → Whisparr Sync."
            : "Someone who can change the Whisparr Sync settings can resume them.");

    // Has the user pause as the first such request reaches Whisparr. The answer says whether that came.
    private static Func<bool> PauseOnceAt(WhisparrSyncHost host, string request)
    {
        var paused = false;
        host.Whisparr.Arriving = async sent =>
        {
            if (!paused && sent.ToString() == request)
            {
                paused = true;
                Assert.Equal(
                    DownloadsPauseOutcome.Done, (await host.PostAsync<DownloadsPauseResult>("downloads/pause")).Outcome);
            }
        };
        return () => paused;
    }

    private static async Task<WhisparrSyncHost> StartSearchableAsync(bool monitored = true)
    {
        var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored);
        host.Whisparr.HoldsIndexer("Harbour Index");
        return host;
    }

    private static async Task<WhisparrSyncHost> StartPausedAsync(bool monitored = true)
    {
        var host = await StartSearchableAsync(monitored);
        Assert.Equal(
            DownloadsPauseOutcome.Done, (await host.PostAsync<DownloadsPauseResult>("downloads/pause")).Outcome);
        host.Whisparr.Forget();
        return host;
    }

    private static async Task<string> RefusalOfAsync(WhisparrSyncHost host, string route)
        => WhisparrSyncHost.RefusalKindIn(await host.PostAsync<JsonObject>(route));
}
