using System.Net;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Syncing;

// A sync of a library in two folders, which Whisparr has a root folder for each of. A scene Whisparr has
// follows its file from one to the other.
public sealed class RegistrationFollowsItsFilesTests
{
    private const string Other = "/data-two";

    // Whisparr rewrites its record of the file to the new folder without a look at it, and finds the file
    // there when it reads the folder. The lookup names the scene's number and its folder, so the scene is not
    // looked up again.
    [Fact]
    public async Task ASceneIsMovedToTheFolderOfItsFile()
    {
        await using var host = await SyncedAsync();
        await MoveTheFileAsync(host);

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        var scene = Assert.Single(host.Whisparr.Scenes);
        Assert.Equal(
            [$"PUT movie/{scene["id"]}", "RescanMovie"],
            host.Whisparr.Writes.Select(sent => sent.Json!["name"]?.GetValue<string>() ?? sent.ToString()));
        Assert.Equal(
            (Other, Other + "/owned", Other + "/owned/scene.mp4"),
            (Text(scene, "rootFolderPath"), Text(scene, "path"), Text(scene["movieFile"]!, "path")));
        var requests = host.Whisparr.Requests.Select(sent => sent.ToString()).ToList();
        var move = requests.IndexOf($"PUT movie/{scene["id"]}");
        Assert.Equal(["POST movie/list", $"GET movie/{scene["id"]}"], requests[(move - 2)..move]);
        Assert.Equal("Nothing was added. 1 scene already in Whisparr, 1 moved to another folder. 1 file linked.", said);
    }

    [Theory]
    [InlineData("the move is refused")]
    [InlineData("the move is lost")]
    [InlineData("no root folder")]
    public async Task ASceneThatDidNotFollowItsFileFollowsItWithALaterSync(string why)
    {
        await using var host = await SyncedAsync();
        await MoveTheFileAsync(host);
        var other = host.Whisparr.RootFolders.Single(root => Text(root!.AsObject(), "path") == Other);
        switch (why)
        {
            case "the move is refused":
                host.Whisparr.Answering = sent => sent.Method == HttpMethod.Put
                    ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
                    : null;
                break;
            case "the move is lost":
                host.Whisparr.Answering = sent => sent.Method == HttpMethod.Put ? WhisparrDouble.Lost() : null;
                break;
            default:
                await host.PutAsync<JsonObject>(
                    "addressing/folder-mappings",
                    new { coveRoot = host.Configuration.CovePaths[1].Path, instancePath = Other });
                host.Whisparr.RootFolders.Remove(other);
                break;
        }

        await host.HoldSetupAsync();
        await host.SyncLibraryAsync();

        Assert.Equal(WhisparrDouble.RootFolder + "/owned", Text(host.Whisparr.Scenes[0], "path"));

        host.Whisparr.Answering = null;
        if (why == "no root folder")
        {
            host.Whisparr.RootFolders.Add(other);
        }

        await host.HoldSetupAsync();
        await host.SyncLibraryAsync();

        Assert.Equal(Other + "/owned/scene.mp4", Text(host.Whisparr.Scenes[0]["movieFile"]!, "path"));
    }

    [Fact]
    public async Task ASceneInALibraryFolderCoveHasTwiceStaysWhereItIs()
    {
        await using var host = await SyncedAsync();
        host.NameTwice(host.LibraryFolder);

        await host.SyncLibraryAsync();

        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr made a folder of its own for the scene before Cove added anything.
    [Fact]
    public async Task ASceneInAnotherFolderOfTheSameRootFolderIsMovedAndIsNotSaidToChangeRootFolder()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        var library = await host.FinishSetupAsync();
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene));
        await host.AddFileAsync(library + "/owned/scene.mp4", await host.Library.SceneAsync(ExampleLibrary.OwnedScene));
        await host.HoldSetupAsync();

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.Equal(WhisparrDouble.RootFolder, Text(host.Whisparr.Scenes[0], "rootFolderPath"));
        Assert.Equal("Nothing was added. 1 scene already in Whisparr, 1 moved to another folder. 1 file linked.", said);
    }

    [Fact]
    public async Task AMovedSceneIsMonitoredToo()
    {
        await using var host = await SyncedAsync();
        await MoveTheFileAsync(host);

        var said = (await host.SyncLibraryAsync(alsoMonitor: true)).Summaries[^1];

        Assert.StartsWith(
            "Nothing was added. 1 scene already in Whisparr, 1 moved to another folder, 1 monitored. ", said, StringComparison.Ordinal);
        Assert.True(host.Whisparr.Scenes[0]["monitored"]!.GetValue<bool>());
    }

    // Whisparr saves the whole scene for the import and for the change. Of two at the same time, one is lost.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task ASceneIsMonitoredAndHasItsFileAfterTheImport(int readsBefore)
    {
        await using var host = await SyncedAsync();
        await MoveTheFileAsync(host);
        host.Whisparr.FinishRefreshes();
        ForgetTheFile(host);
        host.Whisparr.ReadsBeforeAnImportBegins = readsBefore;

        var said = (await host.SyncLibraryAsync(alsoMonitor: true)).Summaries[^1];

        host.Whisparr.FinishRefreshes();
        Assert.StartsWith(
            "Nothing was added. 1 scene already in Whisparr, 1 moved to another folder, 1 monitored. ", said, StringComparison.Ordinal);
        Assert.True(host.Whisparr.Scenes[0]["monitored"]!.GetValue<bool>());
        Assert.True(host.Whisparr.Scenes[0]["hasFile"]!.GetValue<bool>());
    }

    // An import that did not begin yet can still fail. A change during an import can take the file from the
    // scene. Whisparr would download the scene in both cases.
    [Theory]
    [InlineData("queued")]
    [InlineData("started")]
    public async Task ASceneWhoseImportDoesNotEndIsNotMonitored(string status)
    {
        await using var host = await SyncedAsync(new WakesAtOnce());
        await MoveTheFileAsync(host);
        ForgetTheFile(host);
        host.Whisparr.FinishRefreshes();
        var import = host.Whisparr.HoldsCommand("ManualImport", "files", 1, status);
        import["body"]!["files"] = new JsonArray(new JsonObject { ["movieId"] = host.Whisparr.Scenes[0]["id"]!.DeepClone() });

        var said = (await host.SyncLibraryAsync(alsoMonitor: true)).Summaries[^1];

        Assert.StartsWith(
            "Nothing was added. 1 scene already in Whisparr, 1 moved to another folder, 1 not monitored. ", said, StringComparison.Ordinal);
        Assert.False(host.Whisparr.Scenes[0]["monitored"]!.GetValue<bool>());
    }

    [Fact]
    public async Task AnUnmonitorDuringTheImportStandsAndLeavesTheFile()
    {
        await using var host = await SyncedAsync();
        await MoveTheFileAsync(host);
        host.Whisparr.FinishRefreshes();
        ForgetTheFile(host);
        host.Whisparr.Scenes[0]["monitored"] = true;
        host.Whisparr.ReadsBeforeAnImportBegins = 0;
        var pressed = RefusalKind.NotConfigured;
        var listsRead = 0;
        host.Whisparr.Arriving = async sent =>
        {
            if (sent.Is(HttpMethod.Get, "command") && ++listsRead == 1)
            {
                pressed = (await host.PostAsync<SceneActionResult>("scene/1/unmonitor")).Refusal.Kind;
            }
        };

        await host.SyncLibraryAsync(alsoMonitor: true);

        host.Whisparr.FinishRefreshes();
        Assert.Equal(RefusalKind.None, pressed);
        Assert.False(host.Whisparr.Scenes[0]["monitored"]!.GetValue<bool>());
        Assert.True(host.Whisparr.Scenes[0]["hasFile"]!.GetValue<bool>());
    }

    [Fact]
    public async Task AQualityProfileChosenDuringTheImportStandsAndLeavesTheFile()
    {
        await using var host = await SyncedAsync();
        await MoveTheFileAsync(host);
        host.Whisparr.FinishRefreshes();
        ForgetTheFile(host);
        host.Whisparr.ReadsBeforeAnImportBegins = 0;
        var chosen = host.Whisparr.HoldsQualityProfile("Ultra-HD")["id"]!.GetValue<int>();
        var pressed = RefusalKind.NotConfigured;
        host.Whisparr.Arriving = async _ =>
        {
            if (pressed is RefusalKind.NotConfigured && host.Whisparr.Commands.Any(command =>
                command["name"]!.GetValue<string>() == "ManualImport"
                && command["status"]!.GetValue<string>() == "started"))
            {
                pressed = RefusalKind.None;
                pressed = (await host.PostAsync<QualityProfileChangeResult>(
                    "scene/1/quality-profile", new { qualityProfileId = chosen })).Refusal.Kind;
            }
        };

        await host.SyncLibraryAsync(alsoMonitor: true);

        host.Whisparr.FinishRefreshes();
        Assert.Equal(RefusalKind.None, pressed);
        Assert.Equal(chosen, host.Whisparr.Scenes[0]["qualityProfileId"]!.GetValue<int>());
        Assert.True(host.Whisparr.Scenes[0]["hasFile"]!.GetValue<bool>());
    }

    [Fact]
    public async Task AMonitorDuringTheImportStandsAndLeavesTheFile()
    {
        await using var host = await SyncedAsync();
        await MoveTheFileAsync(host);
        host.Whisparr.FinishRefreshes();
        ForgetTheFile(host);
        host.Whisparr.ReadsBeforeAnImportBegins = 0;
        var pressed = RefusalKind.NotConfigured;
        host.Whisparr.Arriving = async _ =>
        {
            if (pressed is RefusalKind.NotConfigured && host.Whisparr.Commands.Any(command =>
                command["name"]!.GetValue<string>() == "ManualImport"
                && command["status"]!.GetValue<string>() == "started"))
            {
                pressed = RefusalKind.None;
                pressed = (await host.PostAsync<SceneActionResult>("scene/1/monitor")).Refusal.Kind;
            }
        };

        // Nothing reads the commands after the import of a sync that does not monitor.
        await host.SyncLibraryAsync();
        await host.GetAsync<SceneDetailView>("scene/1");

        host.Whisparr.FinishRefreshes();
        Assert.Equal(RefusalKind.None, pressed);
        Assert.True(host.Whisparr.Scenes[0]["monitored"]!.GetValue<bool>());
        Assert.True(host.Whisparr.Scenes[0]["hasFile"]!.GetValue<bool>());
    }

    [Fact]
    public async Task AnUnmonitorDuringAnOlderMonitorStandsWhileTheImportRuns()
    {
        await using var host = await SyncedAsync();
        host.Whisparr.FinishRefreshes();
        host.Whisparr.Scenes[0]["monitored"] = false;
        var import = host.Whisparr.HoldsCommand("ManualImport", "files", 1, "started");
        import["body"]!["files"] = new JsonArray(new JsonObject { ["movieId"] = host.Whisparr.Scenes[0]["id"]!.DeepClone() });
        var newer = RefusalKind.NotConfigured;
        var listsRead = 0;
        host.Whisparr.Arriving = async sent =>
        {
            if (!sent.Is(HttpMethod.Get, "command"))
            {
                return;
            }

            if (++listsRead == 1)
            {
                newer = (await host.PostAsync<SceneActionResult>("scene/1/unmonitor")).Refusal.Kind;
            }
            else
            {
                import["status"] = "completed";
            }
        };

        var older = (await host.PostAsync<SceneActionResult>("scene/1/monitor")).Refusal.Kind;

        Assert.Equal(RefusalKind.SceneIsAlreadyInThatState, newer);
        Assert.Equal(RefusalKind.InstanceDidNotReportTheChange, older);
        Assert.False(host.Whisparr.Scenes[0]["monitored"]!.GetValue<bool>());
    }

    [Fact]
    public async Task AMovedSceneWhoseImportWhisparrRefusedIsNotMonitored()
    {
        await using var host = await SyncedAsync();
        await MoveTheFileAsync(host);
        ForgetTheFile(host);
        // The move sends a command of its own, which Whisparr takes.
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "command")
            && sent.Json!["name"]!.GetValue<string>() == "ManualImport"
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
            : null;

        var said = (await host.SyncLibraryAsync(alsoMonitor: true)).Summaries[^1];

        Assert.StartsWith(
            "Nothing was added. 1 scene already in Whisparr, 1 moved to another folder, 1 not monitored. ", said, StringComparison.Ordinal);
        Assert.False(host.Whisparr.Scenes[0]["monitored"]!.GetValue<bool>());
    }

    // Whisparr forgets an import that waited when it restarted, and the scene is in its folder with no file.
    [Fact]
    public async Task ASceneInItsFolderWithNoFileGetsItsFileAgain()
    {
        await using var host = await SyncedAsync();
        ForgetTheFile(host);

        await host.SyncLibraryAsync();

        Assert.Equal(["POST command"], host.Whisparr.Writes.Select(sent => sent.ToString()));
        Assert.True(host.Whisparr.Scenes[0]["hasFile"]!.GetValue<bool>());
    }

    // Whisparr drops its record of the scene's file when the folder it is moved to holds none.
    [Fact]
    public async Task ASceneWhoseFileCannotBeLinkedIsNotMoved()
    {
        await using var host = await SyncedAsync();
        File.Delete(await MoveTheFileAsync(host));

        await host.SyncLibraryAsync();

        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal(WhisparrDouble.RootFolder, Text(host.Whisparr.Scenes[0], "rootFolderPath"));
    }

    [Fact]
    public async Task ASceneWhoseImportWhisparrRefusedIsMonitoredByTheSyncThatImportsIt()
    {
        await using var host = await SyncedAsync();
        ForgetTheFile(host);
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "command")
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
            : null;

        await host.SyncLibraryAsync(alsoMonitor: true);

        Assert.False(host.Whisparr.Scenes[0]["monitored"]!.GetValue<bool>());

        host.Whisparr.Answering = _ => null;
        await host.SyncLibraryAsync(alsoMonitor: true);

        Assert.True(host.Whisparr.Scenes[0]["monitored"]!.GetValue<bool>());
    }

    // The scene is recorded where none of its files are until a later run moves it, so the run fails. An
    // answer that did not arrive is no refusal.
    [Theory]
    [InlineData(
        false,
        "Nothing was added. Whisparr refused the scene. The reason is in Whisparr's System → Log Files.")]
    [InlineData(true, "0 scenes added, 1 not confirmed by Whisparr.")]
    public async Task AMoveWhisparrDidNotTakeFailsTheRunAndHandsNoFileOver(bool lost, string said)
    {
        await using var host = await SyncedAsync();
        await MoveTheFileAsync(host);
        ForgetTheFile(host);
        host.Whisparr.Answering = sent => (sent.Method.Method, lost) switch
        {
            ("PUT", true) => WhisparrDouble.Lost(),
            ("PUT", false) => WhisparrDouble.Json(
                HttpStatusCode.BadRequest,
                $$"""[{"errorMessage":"Path '{{WhisparrDouble.RootFolder}}/it's here' is already configured for an existing movie"}]"""),
            _ => null,
        };

        await host.SyncLibraryAsync();

        host.AssertFailed(said);
        Assert.EndsWith(
            lost
                ? "to the library sync: no answer arrived"
                : "refused it: answered 400: Path (left out) is already configured for an existing movie",
            Assert.Single(
                host.Log.Lines,
                line => line.Message.Contains(ExampleLibrary.OwnedScene, StringComparison.Ordinal)).Message,
            StringComparison.Ordinal);
        Assert.StartsWith("PUT movie/", Assert.Single(host.Whisparr.Writes).ToString(), StringComparison.Ordinal);
    }

    // Only the add's refusal said that Whisparr has the scene, and nothing says where.
    [Fact]
    public async Task ASceneWhoseFolderWhisparrDidNotSayIsNotConfirmed()
    {
        await using var host = await SyncedAsync();
        await MoveTheFileAsync(host);
        host.Whisparr.Answering = sent => sent.Method == HttpMethod.Get
            && sent.ToString().StartsWith("GET movie", StringComparison.Ordinal)
            || sent.Is(HttpMethod.Post, "movie/list")
                ? WhisparrDouble.Lost()
                : null;

        await host.SyncLibraryAsync();

        host.AssertFailed("0 scenes added, 1 not confirmed by Whisparr.");
        Assert.Equal(["POST movie"], host.Whisparr.Writes.Select(sent => sent.ToString()));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // One scene, which an earlier sync added at the first library folder.
    private static async Task<WhisparrSyncHost> SyncedAsync(TimeProvider? clock = null)
    {
        var host = await WhisparrSyncHost.StartAsync(clock: clock);
        var one = await host.FinishSetupAsync();
        var two = host.AddLibraryFolder(Other);
        host.Whisparr.HoldsRootFolder(Other);
        await host.AddFileAsync(two + "/other/film.mp4");
        host.Whisparr.Knows(ExampleLibrary.OwnedScene);
        await host.AddFileAsync(one + "/owned/scene.mp4", await host.Library.SceneAsync(ExampleLibrary.OwnedScene));
        await host.HoldSetupAsync();
        await host.SyncLibraryAsync();
        Assert.Single(host.Whisparr.SceneFiles);
        host.Whisparr.Forget();
        return host;
    }

    // To the second library folder.
    private static async Task<string> MoveTheFileAsync(WhisparrSyncHost host)
    {
        await using (var db = host.NewContext())
        {
            await db.VideoFiles.Where(file => file.VideoId == 1).ExecuteDeleteAsync(Ct);
        }

        File.Delete(host.LibraryFolder + "/owned/scene.mp4");
        return await host.AddFileAsync(host.Configuration.CovePaths[1].Path + "/owned/scene.mp4", videoId: 1);
    }

    private static void ForgetTheFile(WhisparrSyncHost host)
    {
        host.Whisparr.SceneFiles.Clear();
        host.Whisparr.Scenes[0]["hasFile"] = false;
        host.Whisparr.Scenes[0].Remove("movieFile");
    }

    private static string Text(JsonNode row, string member) => row[member]!.GetValue<string>();
}
