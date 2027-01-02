using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Syncing;

// Whisparr answers an import before it runs it, and calls one that failed completed. It downloads a monitored
// scene that has no file, and the library has the file of these.
public sealed class MonitorAfterImportTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(2)]
    public async Task ASceneWhoseImportFailedIsMonitoredByTheSyncThatImportsIt(int? readsBefore)
    {
        await using var host = await StartAsync();
        host.Whisparr.FailsImports = true;
        host.Whisparr.ReadsBeforeAnImportBegins = readsBefore;

        var said = await SyncAsync(host);

        Assert.StartsWith("1 scene added, 1 not monitored. ", said, StringComparison.Ordinal);
        Assert.False(IsMonitored(host));

        host.Whisparr.FailsImports = false;
        said = await SyncAsync(host);

        Assert.StartsWith(
            "Nothing was added. 1 scene monitored, 1 already in Whisparr. ", said, StringComparison.Ordinal);
        Assert.Equal((true, true), (IsMonitored(host), HasFile(host)));
    }

    [Fact]
    public async Task ASceneWhoseFileIsRecordedLateIsMonitoredAfterThat()
    {
        await using var host = await StartAsync();
        host.Whisparr.ReadsBeforeAnImportBegins = 5;
        var hadItsFile = false;
        host.Whisparr.Arriving = sent =>
        {
            hadItsFile |= sent.Method == HttpMethod.Patch && HasFile(host);
            return Task.CompletedTask;
        };

        var said = await SyncAsync(host);

        Assert.StartsWith("1 scene added, 1 monitored. ", said, StringComparison.Ordinal);
        Assert.True(hadItsFile);
        Assert.Equal((true, true), (IsMonitored(host), HasFile(host)));
    }

    [Theory]
    [InlineData(1, "1 monitored", true)]
    [InlineData(int.MaxValue, "1 not monitored", false)]
    public async Task ASceneIsMonitoredOnlyOnceWhisparrSaysThatItHasTheFile(int unread, string counted, bool monitored)
    {
        await using var host = await StartAsync(new WakesAtOnce());
        var reads = 0;
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "movie/list") && IsHandedOver(host)
            && reads++ < unread
                ? WhisparrDouble.Error()
                : null;

        var said = await SyncAsync(host);

        Assert.StartsWith($"1 scene added, {counted}. ", said, StringComparison.Ordinal);
        Assert.Equal(monitored, IsMonitored(host));
    }

    // The library has the scene under two spellings of the address of StashDB. The first one that a sync
    // reaches has no file.
    [Theory]
    [InlineData(
        false,
        "1 scene added, 1 monitored, 1 moved to another folder, 1 already in Whisparr. ",
        "Nothing was added. 2 scenes monitored, 2 already in Whisparr. ")]
    [InlineData(
        true,
        "1 scene added, 1 moved to another folder, 1 already in Whisparr, 1 not monitored. ",
        "Nothing was added. 2 scenes already in Whisparr, 1 not monitored. ")]
    public async Task ASceneThatTwoVideosHaveIsMonitoredOnlyWithTheFileOfOne(
        bool fails, string counted, string countedAgain)
    {
        await using var host = await StartAsync();
        await host.Library.AddAsync("video", ExampleLibrary.OwnedScene, "https://stashdb.org/graphql");
        host.Whisparr.FailsImports = fails;

        var said = await SyncAsync(host);

        Assert.StartsWith(counted, said, StringComparison.Ordinal);
        Assert.Equal(!fails, IsMonitored(host));

        said = await SyncAsync(host);

        Assert.StartsWith(countedAgain, said, StringComparison.Ordinal);
        Assert.Equal(!fails, IsMonitored(host));
    }

    // The other video has the same ID, and it is in another metadata source.
    [Fact]
    public async Task ASceneThatTheLibraryHasNoFileOfIsMonitored()
    {
        await using var host = await StartAsync();
        await host.Library.SceneAsync(ExampleLibrary.OtherScene);
        await host.AddFileAsync(
            host.LibraryFolder + "/other/scene.mp4",
            await host.Library.SceneAsync(ExampleLibrary.OtherScene, endpoint: "https://theporndb.net/graphql"));

        var said = await SyncAsync(host);

        Assert.StartsWith("2 scenes added, 2 monitored. ", said, StringComparison.Ordinal);
        Assert.True(host.Whisparr.SceneRow(ExampleLibrary.OtherScene)["monitored"]!.GetValue<bool>());
    }

    // The file of the movie is not the file of the scene.
    [Fact]
    public async Task ASceneWhoseIdAMovieHasTooIsMonitoredWithoutAFile()
    {
        await using var host = await StartAsync();
        await host.Library.SceneAsync(ExampleLibrary.OtherScene);
        await host.GiveSceneIdAsync(
            await host.TakeMovieAsync(host.Whisparr.HoldsMovie()), ExampleLibrary.OtherScene);

        var said = await SyncAsync(host);

        Assert.StartsWith("2 scenes added, 2 monitored. ", said, StringComparison.Ordinal);
        Assert.True(host.Whisparr.SceneRow(ExampleLibrary.OtherScene)["monitored"]!.GetValue<bool>());
    }

    [Fact]
    public async Task ASceneWhoseFileWasRecordedBeforeIsMonitoredWithNoImport()
    {
        await using var host = await StartAsync();
        await host.SyncLibraryAsync();
        host.Whisparr.FinishRefreshes();
        host.Whisparr.Forget();

        var said = await SyncAsync(host);

        Assert.StartsWith(
            "Nothing was added. 1 scene monitored, ", said, StringComparison.Ordinal);
        Assert.True(IsMonitored(host));
        Assert.StartsWith("PATCH movie/", Assert.Single(host.Whisparr.Writes).ToString(), StringComparison.Ordinal);
    }

    // The user asked for the scene, with or without a file.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APressDuringAnImportThatFailsMonitorsTheScene(bool onTheMissingCard)
    {
        await using var host = await StartAsync();
        host.Whisparr.FailsImports = true;
        host.Whisparr.ReadsBeforeAnImportBegins = 2;
        var pressed = RefusalKind.NotConfigured;
        host.Whisparr.Arriving = async sent =>
        {
            if (pressed is RefusalKind.NotConfigured && IsHandedOver(host) && sent.Is(HttpMethod.Get, "command"))
            {
                pressed = RefusalKind.None;
                pressed = onTheMissingCard
                    ? (await host.PostAsync<MissingSceneActionResult>(
                        $"entity/studio/1/missing/{ExampleLibrary.OwnedScene}/monitor?anyway=true")).Refusal.Kind
                    : (await host.PostAsync<SceneActionResult>("scene/1/monitor")).Refusal.Kind;
            }
        };

        var said = await SyncAsync(host);

        Assert.Equal(RefusalKind.None, pressed);
        Assert.StartsWith("1 scene added, 1 monitored. ", said, StringComparison.Ordinal);
        Assert.Equal((true, false), (IsMonitored(host), HasFile(host)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(int.MaxValue)]
    public async Task ASceneThatWhisparrMonitorsAlreadyStaysSo(int? readsBefore)
    {
        await using var host = await StartAsync(new WakesAtOnce());
        host.Whisparr.FailsImports = true;
        await host.SyncLibraryAsync();
        host.Whisparr.FinishRefreshes();
        host.Whisparr.Scenes[0]["monitored"] = true;
        host.Whisparr.ReadsBeforeAnImportBegins = readsBefore;

        var said = await SyncAsync(host);

        Assert.StartsWith(
            "Nothing was added. 1 scene monitored, 1 already in Whisparr. ", said, StringComparison.Ordinal);
        Assert.True(IsMonitored(host));
    }

    [Fact]
    public async Task ManyImportsAreCheckedWithOneRequest()
    {
        await using var host = await StartAsync();
        for (var number = 0; number < 20; number++)
        {
            var id = $"44444444-4444-4444-8444-4444444444{number:00}";
            host.Whisparr.Knows(id, title: $"Scene {number}");
            await host.AddFileAsync($"{host.LibraryFolder}/more/{number}.mp4", await host.Library.SceneAsync(id));
        }

        var said = await SyncAsync(host);

        Assert.StartsWith("21 scenes added, 21 monitored. ", said, StringComparison.Ordinal);
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Route == "moviefile");
        var lookups = host.Whisparr.Requests.Where(sent => sent.Is(HttpMethod.Post, "movie/list")).ToList();
        Assert.InRange(lookups.Count, 22, 24);
    }

    // One scene with a file, which Whisparr does not have.
    private static async Task<WhisparrSyncHost> StartAsync(TimeProvider? clock = null)
    {
        var host = await ExampleLibrary.StartAsync(held: false, clock: clock);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio, monitored: false);
        await host.HoldSetupAsync();
        return host;
    }

    private static async Task<string> SyncAsync(WhisparrSyncHost host)
        => (await host.SyncLibraryAsync(alsoMonitor: true)).Summaries[^1];

    private static bool IsHandedOver(WhisparrSyncHost host)
        => host.Whisparr.Commands.Exists(command => command["name"]!.GetValue<string>() == "ManualImport");

    private static bool IsMonitored(WhisparrSyncHost host)
        => host.Whisparr.SceneRow(ExampleLibrary.OwnedScene)["monitored"]!.GetValue<bool>();

    private static bool HasFile(WhisparrSyncHost host)
        => host.Whisparr.SceneRow(ExampleLibrary.OwnedScene)["hasFile"] is JsonValue has && has.GetValue<bool>();
}
