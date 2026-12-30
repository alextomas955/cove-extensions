using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Adding;

// Whisparr reads a studio and refreshes each scene that it adds inside that command. Where the refresh
// changes the scene's folder, Whisparr saves the scene as it was when the refresh began. Scene 1 of Cove
// is the scene that Whisparr is refreshing, or is about to.
public sealed class SceneWritesTests
{
    private const string Scene = ExampleLibrary.OwnedScene;

    public static TheoryData<string, int> Presses()
    {
        var presses = new TheoryData<string, int>();
        foreach (var press in new[]
        {
            "card monitor", "card unmonitor", "card exclude", "card selection monitor", "card selection unmonitor",
            "card selection exclude", "tab monitor", "tab unmonitor", "tab exclude", "tab profile",
            "library selection monitor", "library selection unmonitor", "library sync",
        })
        {
            presses.Add(press, 0);
            presses.Add(press, 1);
            presses.Add(press, 2);
        }

        return presses;
    }

    // The refresh is running at the change, or begins after it. Some presses read the commands before it.
    // A refresh that runs during the import of a library sync undoes that too, and the sync then does not
    // monitor the scene.
    [Theory]
    [MemberData(nameof(Presses))]
    public async Task AChangeToASceneThatWhisparrIsRefreshingStands(string press, int readsBefore)
    {
        var (host, scene) = await StartWhileWhisparrReadsAsync(press, readsBefore);
        await using var _ = host;
        var profile = host.Whisparr.HoldsQualityProfile("Ultra-HD")["id"]!.GetValue<int>();

        Assert.Equal(RefusalKind.None, await PressAsync(host, press, profile));

        host.Whisparr.FinishRefreshes();
        Assert.EndsWith("Example Performer", scene["path"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(press == "tab profile" ? profile : 1, scene["qualityProfileId"]!.GetValue<int>());
        Assert.Equal(
            press == "tab profile" || press.EndsWith(" monitor", StringComparison.Ordinal)
                || (press == "library sync" && readsBefore > 0),
            scene["monitored"]!.GetValue<bool>());
        Assert.Equal(press == "library sync" && readsBefore > 0, scene["hasFile"]!.GetValue<bool>());
        Assert.Equal(press.EndsWith("exclude", StringComparison.Ordinal) ? 1 : 0, host.Whisparr.Exclusions.Count);
    }

    // The refresh does not end, so the change can still be lost.
    [Theory]
    [InlineData("card monitor")]
    [InlineData("card unmonitor")]
    [InlineData("card exclude")]
    [InlineData("tab monitor")]
    [InlineData("tab profile")]
    public async Task AChangeThatCanStillBeLostIsNotReportedAsMade(string press)
    {
        var clock = new WakesAtOnce();
        var (host, _) = await StartWhileWhisparrReadsAsync(press, readsBefore: int.MaxValue, clock);
        await using var _ = host;
        var profile = host.Whisparr.HoldsQualityProfile("Ultra-HD")["id"]!.GetValue<int>();
        var began = clock.GetTimestamp();

        Assert.Equal(RefusalKind.InstanceDidNotReportTheChange, await PressAsync(host, press, profile));

        Assert.InRange(clock.GetElapsedTime(began), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8));
        Assert.Empty(host.Whisparr.Exclusions);
    }

    // Another tab, or a press while a job runs. The refresh undoes both changes, and the older one must not
    // be sent again after the newer one. A press that finds the scene as it asks sends nothing itself.
    [Theory]
    [InlineData("tab profile", "tab profile", false)]
    [InlineData("card monitor", "tab unmonitor", false)]
    [InlineData("card monitor", "tab unmonitor", true)]
    [InlineData("card monitor", "tab exclude", true)]
    [InlineData("card monitor", "card selection unmonitor", true)]
    [InlineData("card selection monitor", "card unmonitor", false)]
    [InlineData("card selection monitor", "tab unmonitor", true)]
    [InlineData("library sync", "tab unmonitor", true)]
    public async Task TheNewerOfTwoChangesToASceneStands(string older, string newer, bool afterTheRefresh)
    {
        // A press on a card reads the commands once before its change, and the refresh has to run then.
        var (host, scene) = await StartWhileWhisparrReadsAsync(older, readsBefore: older == "card monitor" ? 1 : 0);
        await using var _ = host;
        var profiles = new[] { "Ultra-HD", "HD-1080p" }
            .Select(name => host.Whisparr.HoldsQualityProfile(name)["id"]!.GetValue<int>()).ToArray();
        var olderGoesOn = new TaskCompletionSource();
        var newerGoesOn = new TaskCompletionSource();
        using var waiting = new SemaphoreSlim(0);
        var asked = 0;
        host.Whisparr.Arriving = async sent =>
        {
            // The change of a profile meets the newer one before it is sent, and the others after it.
            if (sent.Is(HttpMethod.Get, "command") && (older == "tab profile" || host.Whisparr.Writes.Count > 0))
            {
                var goesOn = Interlocked.Increment(ref asked) == 1 ? olderGoesOn : newerGoesOn;
                waiting.Release();
                await goesOn.Task.WaitAsync(WhisparrSyncHost.Budget, Ct);
            }
        };

        var first = Task.Run(() => PressAsync(host, older, profiles[0]), Ct);
        Assert.True(await waiting.WaitAsync(WhisparrSyncHost.Budget, Ct));
        if (afterTheRefresh)
        {
            host.Whisparr.FinishRefreshes();
            newerGoesOn.SetResult();
            await PressAsync(host, newer, profiles[1]);
        }
        else
        {
            var second = Task.Run(() => PressAsync(host, newer, profiles[1]), Ct);
            Assert.True(await waiting.WaitAsync(WhisparrSyncHost.Budget, Ct));
            host.Whisparr.FinishRefreshes();
            newerGoesOn.SetResult();
            Assert.Equal(RefusalKind.None, await second);
        }

        olderGoesOn.SetResult();
        await first;

        if (older == "tab profile")
        {
            Assert.Equal(profiles[1], scene["qualityProfileId"]!.GetValue<int>());
        }
        else
        {
            Assert.False(scene["monitored"]!.GetValue<bool>());
        }
    }

    // The older press read the scene before the newer one changed it, so it finds the scene as it asks. The
    // refresh then undoes the newer change, which has to be sent again.
    [Theory]
    [InlineData("tab monitor", "tab unmonitor")]
    [InlineData("tab monitor", "card unmonitor")]
    public async Task AnOlderPressThatFindsTheSceneAsItAsksLeavesTheNewerChange(string older, string newer)
    {
        var (host, scene) = await StartWhileWhisparrReadsAsync(newer, readsBefore: 1);
        await using var _ = host;
        var olderGoesOn = new TaskCompletionSource();
        var newerGoesOn = new TaskCompletionSource();
        using var waiting = new SemaphoreSlim(0);
        var listsRead = 0;
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.Is(HttpMethod.Get, "exclusions") && Interlocked.Increment(ref listsRead) == 1)
            {
                waiting.Release();
                await olderGoesOn.Task.WaitAsync(WhisparrSyncHost.Budget, Ct);
            }
            else if (sent.Is(HttpMethod.Get, "command") && host.Whisparr.Writes.Count > 0)
            {
                waiting.Release();
                await newerGoesOn.Task.WaitAsync(WhisparrSyncHost.Budget, Ct);
            }
        };

        var first = Task.Run(() => PressAsync(host, older, profile: 0), Ct);
        Assert.True(await waiting.WaitAsync(WhisparrSyncHost.Budget, Ct));
        var second = Task.Run(() => PressAsync(host, newer, profile: 0), Ct);
        Assert.True(await waiting.WaitAsync(WhisparrSyncHost.Budget, Ct));
        olderGoesOn.SetResult();
        await first;
        host.Whisparr.FinishRefreshes();
        newerGoesOn.SetResult();

        Assert.Equal(RefusalKind.None, await second);
        Assert.False(scene["monitored"]!.GetValue<bool>());
    }

    // A sync can monitor the scene at any moment, and Whisparr downloads a monitored scene even while it is
    // excluded.
    [Theory]
    [InlineData("tab exclude")]
    [InlineData("card exclude")]
    [InlineData("card selection exclude")]
    [InlineData("library selection exclude")]
    public async Task ASceneMonitoredJustBeforeItIsExcludedIsUnmonitored(string press)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: false);
        var scene = host.Whisparr.SceneRow(Scene);
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Is(HttpMethod.Get, "exclusions"))
            {
                scene["monitored"] = true;
            }

            return Task.CompletedTask;
        };

        Assert.Equal(RefusalKind.None, await PressAsync(host, press, profile: 0));

        Assert.False(scene["monitored"]!.GetValue<bool>());
        Assert.Single(host.Whisparr.Exclusions);
    }

    // Whisparr names the scene that it refreshes just after it loaded it, so the one it names can be the
    // one before. The scene of the press is loaded before the press here, and saved after the last title.
    [Theory]
    [InlineData(RefusalKind.None, "Another Scene", "Third Scene")]
    [InlineData(RefusalKind.None, "Another Scene", "Another Scene", "Owned Scene", "Third Scene")]
    [InlineData(RefusalKind.None, "Owned Scene", "Third Scene")]
    [InlineData(RefusalKind.InstanceDidNotReportTheChange, "Another Scene")]
    [InlineData(RefusalKind.InstanceDidNotReportTheChange, "Another Scene", "Owned Scene")]
    [InlineData(RefusalKind.InstanceDidNotReportTheChange, "Another Scene", null)]
    public async Task APressWaitsUntilTheReadIsAtAnotherScene(RefusalKind expected, params string?[] titles)
    {
        var (host, scene) = await StartWhileWhisparrReadsAsync("card monitor", int.MaxValue, new WakesAtOnce());
        await using var _ = host;
        var read = host.Whisparr.Commands[^1];
        var saved = scene.DeepClone().AsObject();
        var at = 0;
        host.Whisparr.Answering = sent =>
        {
            if (sent.Is(HttpMethod.Get, "command") && host.Whisparr.Writes.Count > 0)
            {
                var title = titles[Math.Min(at++, titles.Length - 1)];
                read["message"] = title is null ? "Syncing items for Example Studio" : "Updating info for " + title;
                if (at == titles.Length && expected is RefusalKind.None)
                {
                    scene["monitored"] = saved["monitored"]!.DeepClone();
                }
            }

            return null;
        };

        Assert.Equal(expected, await PressAsync(host, "card monitor", profile: 0));

        Assert.True(scene["monitored"]!.GetValue<bool>());
        Assert.Equal(expected is RefusalKind.None ? 2 : 1, host.Whisparr.Writes.Count);
    }

    [Fact]
    public async Task ASelectionDoesNotWaitForAWholeRead()
    {
        var clock = new WakesAtOnce();
        var (host, _) = await StartWhileWhisparrReadsAsync("tab monitor", readsBefore: int.MaxValue, clock);
        await using var _ = host;
        List<int> selected = [1];
        for (var number = 0; number < 20; number++)
        {
            var id = $"44444444-4444-4444-8444-4444444444{number:00}";
            host.Whisparr.AddsWhileItReads(host.Whisparr.Holds(host.Whisparr.Knows(id), monitored: false));
            selected.Add(await host.Library.SceneAsync(id));
        }

        var began = clock.GetTimestamp();
        await host.PostAsync<JobEnqueued>(
            "scenes/batch", new { entityType = "video", verb = "monitor", coveIds = selected });
        var ran = await host.RunJobsAsync();

        Assert.Equal("0 scenes monitored, 21 not confirmed by Whisparr.", ran.Summaries[^1]);
        Assert.InRange(clock.GetElapsedTime(began), TimeSpan.FromSeconds(25), TimeSpan.FromSeconds(45));
    }

    // Whisparr that stopped during a read never refreshes these scenes, and still says that they wait.
    [Fact]
    public async Task ASceneThatNothingRefreshesIsNotWaitedFor()
    {
        var clock = new WakesAtOnce();
        var (host, scene) = await StartWhileWhisparrReadsAsync("card monitor", readsBefore: int.MaxValue, clock);
        await using var _ = host;
        host.Whisparr.Commands.Clear();
        var began = clock.GetTimestamp();

        Assert.Equal(RefusalKind.None, await PressAsync(host, "card monitor", profile: 0));

        Assert.True(scene["monitored"]!.GetValue<bool>());
        Assert.InRange(clock.GetElapsedTime(began), TimeSpan.Zero, TimeSpan.FromSeconds(4));
    }

    [Theory]
    [InlineData("card monitor")]
    [InlineData("tab unmonitor")]
    [InlineData("tab profile")]
    public async Task ARefreshedSceneTakesNoMoreRequests(string press)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true, monitored: press != "card monitor");
        var profile = host.Whisparr.HoldsQualityProfile("Ultra-HD")["id"]!.GetValue<int>();
        host.Whisparr.HoldsCommand("RefreshStudios", "studioIds", 1, "started");

        Assert.Equal(RefusalKind.None, await PressAsync(host, press, profile));

        Assert.Equal(host.Whisparr.Requests[^1], Assert.Single(host.Whisparr.Writes));
    }

    [Fact]
    public async Task AWhisparrThatStopsDuringTheWaitIsNotReportedAsChanged()
    {
        var (host, _) = await StartWhileWhisparrReadsAsync("card monitor", readsBefore: int.MaxValue, new WakesAtOnce());
        await using var _ = host;
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "command")
            ? throw new HttpRequestException("Nothing answers at this address.")
            : null;

        Assert.Equal(RefusalKind.InstanceDidNotReportTheChange, await PressAsync(host, "card monitor", profile: 0));
    }

    private static async Task<(WhisparrSyncHost Host, JsonObject Scene)> StartWhileWhisparrReadsAsync(
        string press, int readsBefore, TimeProvider? clock = null)
    {
        var wasMonitored = press.EndsWith("unmonitor", StringComparison.Ordinal)
            || press.EndsWith("exclude", StringComparison.Ordinal)
            || press == "tab profile";
        var host = await WhisparrSyncHost.StartReadyAsync(held: true, wasMonitored, clock);
        host.Whisparr.NamesPerformersInFolders();
        host.Whisparr.ReadsBeforeARefreshBegins = readsBefore;
        var scene = host.Whisparr.SceneRow(Scene);
        host.Whisparr.AddsWhileItReads(scene);
        return (host, scene);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<RefusalKind> PressAsync(WhisparrSyncHost host, string press, int profile)
    {
        var verb = press.Split(' ')[^1];
        switch (press)
        {
            case "tab profile":
                return (await host.PostAsync<QualityProfileChangeResult>(
                    "scene/1/quality-profile", new { qualityProfileId = profile })).Refusal.Kind;
            case "library sync":
                await host.SyncLibraryAsync(alsoMonitor: true);
                return RefusalKind.None;
            case var _ when press.StartsWith("card selection", StringComparison.Ordinal):
                await host.PostAsync<JsonObject>(
                    "entity/studio/1/missing/bulk-monitor", new { providerSceneIds = new[] { Scene }, verb });
                await host.RunJobsAsync();
                return RefusalKind.None;
            case var _ when press.StartsWith("card", StringComparison.Ordinal):
                return (await host.PostAsync<MissingSceneActionResult>(
                    $"entity/studio/1/missing/{Scene}/{verb}?anyway=true")).Refusal.Kind;
            case var _ when press.StartsWith("library selection", StringComparison.Ordinal):
                await host.PostAsync<JobEnqueued>(
                    "scenes/batch", new { entityType = "video", verb, coveIds = new[] { 1 } });
                await host.RunJobsAsync();
                return RefusalKind.None;
            default:
                return (await host.PostAsync<SceneActionResult>($"scene/1/{verb}")).Refusal.Kind;
        }
    }
}
