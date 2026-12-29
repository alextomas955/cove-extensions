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

    // Whisparr rewrites its record of the file to the new folder without a look at it, so the link is there
    // before the move. The lookup names the scene's number and its folder, so the scene is not looked up again.
    [Fact]
    public async Task ASceneIsMovedToTheRootFolderOfItsFileOnceTheLinkIsThere()
    {
        await using var host = await SyncedAsync();
        await MoveTheFileAsync(host);
        var linksAtTheMove = 0;
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Method == HttpMethod.Put)
            {
                linksAtTheMove = LinksIn(host, 1).Count;
            }

            return Task.CompletedTask;
        };

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.Equal(1, linksAtTheMove);
        var link = InWhisparr(host, Assert.Single(LinksIn(host, 1)));
        var scene = Assert.Single(host.Whisparr.Scenes);
        Assert.Equal(
            [$"PUT movie/{scene["id"]}", "RescanMovie", "ManualImport"],
            host.Whisparr.Writes.Select(sent => sent.Json!["name"]?.GetValue<string>() ?? sent.ToString()));
        Assert.Equal(
            (Other, link[..link.LastIndexOf('/')], link),
            (Text(scene, "rootFolderPath"), Text(scene, "path"), Text(scene["movieFile"]!, "path")));
        var requests = host.Whisparr.Requests.Select(sent => sent.ToString()).ToList();
        var move = requests.IndexOf($"PUT movie/{scene["id"]}");
        Assert.Equal(["POST movie/list", $"GET movie/{scene["id"]}"], requests[(move - 2)..move]);
        Assert.Empty(LinksIn(host, 0));
        Assert.Equal(
            "Nothing was added. 1 scene moved to another folder. "
                + "1 folder created, 1 file linked, 1 imported by Whisparr, 1 link removed.",
            said);
    }

    // Two library folders on one drive. The moved file keeps its link in the first and gets one in the
    // second.
    [Fact]
    public async Task ASceneWhoseFileMovedOnOneDriveKeepsOneLinkAndItsFileCanBeDeleted()
    {
        await using var host = await SyncedAsync();
        var file = await MoveTheFileOnItsDriveAsync(host);

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.Empty(LinksIn(host, 0));
        Assert.True(WhisparrSyncHost.IsOneFile(file, Assert.Single(LinksIn(host, 1))));
        Assert.EndsWith("1 imported by Whisparr, 1 link removed.", said, StringComparison.Ordinal);

        File.Delete(file);
        await using (var db = host.NewContext())
        {
            Assert.Equal(1, await db.Videos.Where(video => video.Id == 1).ExecuteDeleteAsync(Ct));
        }

        await host.SyncLibraryAsync();

        Assert.Empty(LinksIn(host, 1));
    }

    // The old link has no other name where the file went to another drive, and the new one keeps it where
    // the file stayed on its drive.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnOldLinkThatCannotBeRemovedIsCountedOnceAndTheNextSyncRemovesIt(bool toAnotherDrive)
    {
        await using var host = await SyncedAsync();
        await (toAnotherDrive ? MoveTheFileAsync(host) : MoveTheFileOnItsDriveAsync(host));

        using (WhisparrSyncHost.KeptFromRemoval(Assert.Single(LinksIn(host, 0))))
        {
            var said = (await host.SyncLibraryAsync()).Summaries[^1];

            Assert.EndsWith("1 imported by Whisparr, 1 waiting for a later job.", said, StringComparison.Ordinal);
        }

        Assert.EndsWith(
            ", 1 link removed.", (await host.SyncLibraryAsync()).Summaries[^1], StringComparison.Ordinal);
        Assert.Empty(LinksIn(host, 0));
        Assert.Single(LinksIn(host, 1));
    }

    // The sync comes across it twice, for the scene and for the folder.
    [Fact]
    public async Task AnOldLinkThatCannotBeReadIsCountedOnce()
    {
        await using var host = await SyncedAsync();
        WhisparrSyncHost.PutALinkCoveCannotRead(Path.GetDirectoryName(Assert.Single(LinksIn(host, 0)))!);
        await MoveTheFileOnItsDriveAsync(host);

        Assert.EndsWith(
            "1 link removed, 1 waiting for a later job.",
            (await host.SyncLibraryAsync()).Summaries[^1],
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASceneAddedAgainAfterItsFileMovedLosesItsOldLink(bool toAnotherDrive)
    {
        await using var host = await SyncedAsync();
        await (toAnotherDrive ? MoveTheFileAsync(host) : MoveTheFileOnItsDriveAsync(host));
        host.Whisparr.Scenes.Clear();
        host.Whisparr.SceneFiles.Clear();

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.StartsWith("1 scene added.", said, StringComparison.Ordinal);
        Assert.EndsWith("1 link removed.", said, StringComparison.Ordinal);
        Assert.Empty(LinksIn(host, 0));
        Assert.Single(LinksIn(host, 1));
    }

    // Renamer moves a file at any time. Whisparr still records the scene at the old link, which now is the
    // only name of the file. The sync holds this database while it reads the library, so the file's new
    // place is recorded after it.
    [Fact]
    public async Task ASceneWhoseFileMovesToAnotherDriveAfterTheSyncPassedItKeepsItsOldLinkUntilTheNextSync()
    {
        await using var host = await SyncedAsync();
        host.Whisparr.Knows(ExampleLibrary.OtherScene);
        await host.AddFileAsync(
            host.LibraryFolder + "/second/other.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene));
        var link = Assert.Single(LinksIn(host, 0));
        host.Whisparr.Arriving = sent =>
        {
            if (sent.Is(HttpMethod.Post, "movie"))
            {
                File.Delete(host.LibraryFolder + "/owned/scene.mp4");
            }

            return Task.CompletedTask;
        };

        await host.SyncLibraryAsync();

        Assert.False(File.Exists(host.LibraryFolder + "/owned/scene.mp4"));
        Assert.Contains(link, LinksIn(host, 0));

        await MoveTheFileAsync(host);
        await host.SyncLibraryAsync();

        Assert.DoesNotContain(link, LinksIn(host, 0));
        Assert.Single(LinksIn(host, 1));
    }

    // Whisparr still records the scene's file at the link in the first folder.
    [Fact]
    public async Task TheLinkInTheOldFolderIsKeptUntilWhisparrTookTheMove()
    {
        await using var host = await SyncedAsync();
        await MoveTheFileOnItsDriveAsync(host);
        var refuses = true;
        host.Whisparr.Answering = sent => refuses && sent.Method == HttpMethod.Put
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
            : null;

        await host.SyncLibraryAsync();

        Assert.Single(LinksIn(host, 0));

        refuses = false;
        await host.SyncLibraryAsync();

        Assert.Empty(LinksIn(host, 0));
    }

    // The link is the only name of the file Whisparr records for the scene. With it gone, Whisparr would
    // download the scene again.
    [Theory]
    [InlineData("the move is refused")]
    [InlineData("the move is lost")]
    [InlineData("no root folder")]
    public async Task ASceneThatDidNotFollowItsFileToAnotherDriveKeepsItsOldLinkUntilItDoes(string why)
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

        Assert.Single(LinksIn(host, 0));

        host.Whisparr.Answering = null;
        if (why == "no root folder")
        {
            host.Whisparr.RootFolders.Add(other);
        }

        await host.HoldSetupAsync();
        await host.SyncLibraryAsync();

        Assert.Empty(LinksIn(host, 0));
        Assert.Single(LinksIn(host, 1));
    }

    // Whisparr can go without a root folder for one library path for good, so no sync places every scene.
    [Fact]
    public async Task ASceneThatFollowedItsFileLosesItsOldLinkAlsoWhereAnotherSceneCannotBePlaced()
    {
        await using var host = await SyncedAsync();
        await MoveTheFileAsync(host);
        var unseen = host.AddLibraryFolder("/data3");
        host.Whisparr.Knows(ExampleLibrary.OtherScene);
        await host.AddFileAsync(unseen + "/new/other.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene));
        await host.PutAsync<JsonObject>(
            "addressing/folder-mappings", new { coveRoot = unseen, instancePath = "/data3" });
        await host.HoldSetupAsync();

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.Contains("1 not added to Whisparr", said, StringComparison.Ordinal);
        Assert.Contains("1 link removed", said, StringComparison.Ordinal);
        Assert.Empty(LinksIn(host, 0));
        Assert.Single(LinksIn(host, 1));
    }

    [Fact]
    public async Task ALinkAnEarlierSyncLeftInTheOldFolderIsTakenBack()
    {
        await using var host = await SyncedAsync();
        var old = Assert.Single(LinksIn(host, 0));
        await MoveTheFileOnItsDriveAsync(host);
        await host.SyncLibraryAsync();
        WhisparrSyncHost.LinkAgain(Assert.Single(LinksIn(host, 1)), old);

        await host.SyncLibraryAsync();

        Assert.Empty(LinksIn(host, 0));
        Assert.Single(LinksIn(host, 1));
    }

    // The folder of the scene under the second spelling is the one its links are in. A download client can
    // keep one more link to the file, so the number of links does not show that.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALibraryFolderCoveHasTwiceKeepsItsLinks(bool linkedElsewhereToo)
    {
        await using var host = await SyncedAsync();
        if (linkedElsewhereToo)
        {
            WhisparrSyncHost.LinkAgain(
                host.LibraryFolder + "/owned/scene.mp4", host.LibraryFolder + "/owned/seeding.mp4");
        }

        host.NameTwice(host.LibraryFolder);

        await host.SyncLibraryAsync();

        Assert.Single(LinksIn(host, 0));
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
        Assert.Equal(
            "Nothing was added. 1 scene moved to another folder. "
                + "1 folder created, 1 file linked, 1 imported by Whisparr.",
            said);
    }

    [Fact]
    public async Task AMovedSceneIsMonitoredToo()
    {
        await using var host = await SyncedAsync();
        await MoveTheFileAsync(host);

        var said = (await host.SyncLibraryAsync(alsoMonitor: true)).Summaries[^1];

        Assert.StartsWith(
            "Nothing was added. 1 scene moved to another folder, 1 monitored. ", said, StringComparison.Ordinal);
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
            "Nothing was added. 1 scene moved to another folder, 1 monitored. ", said, StringComparison.Ordinal);
        Assert.True(host.Whisparr.Scenes[0]["monitored"]!.GetValue<bool>());
        Assert.True(host.Whisparr.Scenes[0]["hasFile"]!.GetValue<bool>());
    }

    // An import that did not begin yet loads the scene after the change. A change during an import can take
    // the file from the scene, and Whisparr would then download it.
    [Theory]
    [InlineData("queued", "1 monitored", true)]
    [InlineData("started", "1 not monitored", false)]
    public async Task ASceneWhoseImportDoesNotEndIsMonitoredOnlyWhereTheImportDidNotBegin(
        string status, string counted, bool monitored)
    {
        await using var host = await SyncedAsync(new WakesAtOnce());
        await MoveTheFileAsync(host);
        host.Whisparr.FinishRefreshes();
        var import = host.Whisparr.HoldsCommand("ManualImport", "files", 1, status);
        import["body"]!["files"] = new JsonArray(new JsonObject { ["movieId"] = host.Whisparr.Scenes[0]["id"]!.DeepClone() });

        var said = (await host.SyncLibraryAsync(alsoMonitor: true)).Summaries[^1];

        Assert.StartsWith(
            $"Nothing was added. 1 scene moved to another folder, {counted}. ", said, StringComparison.Ordinal);
        Assert.Equal(monitored, host.Whisparr.Scenes[0]["monitored"]!.GetValue<bool>());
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

    // The file that Whisparr recorded was in the folder the scene left.
    [Fact]
    public async Task AMovedSceneWhoseImportWhisparrRefusedIsNotMonitored()
    {
        await using var host = await SyncedAsync();
        await MoveTheFileAsync(host);
        // The move sends a command of its own, which Whisparr takes.
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "command")
            && sent.Json!["name"]!.GetValue<string>() == "ManualImport"
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
            : null;

        var said = (await host.SyncLibraryAsync(alsoMonitor: true)).Summaries[^1];

        Assert.StartsWith(
            "Nothing was added. 1 scene moved to another folder, 1 not monitored. ", said, StringComparison.Ordinal);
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

    // A folder can be closed at any time, so the setup check passes before that. The file is not handed over
    // where it is: Whisparr would record it under the library's own name, and lose it at the next rename.
    [Fact]
    public async Task WhereNoFolderCanBeMadeASceneGetsItsFileFromTheNextSync()
    {
        await using var host = await SyncedAsync();
        ForgetTheFile(host);
        BlockLinksAfterTheSetupCheck(host);

        await host.SyncLibraryAsync();

        Assert.Empty(host.Whisparr.Writes);

        host.Whisparr.Arriving = _ => Task.CompletedTask;
        WhisparrSyncHost.AllowLinksIn(host.LibraryFolder);
        await host.SyncLibraryAsync();

        Assert.Equal(["POST command"], host.Whisparr.Writes.Select(sent => sent.ToString()));
        var link = Assert.Single(LinksIn(host, 0));
        Assert.Equal(
            WhisparrDouble.RootFolder + link[host.LibraryFolder.Length..],
            Text(host.Whisparr.Scenes[0]["movieFile"]!, "path"));
    }

    // Whisparr downloads a monitored scene that has no file, and the library has the file of this one.
    [Fact]
    public async Task WhereNoFolderCanBeMadeOnlyASceneWhisparrHasTheFileOfIsMonitored()
    {
        await using var host = await SyncedAsync();
        host.Whisparr.Knows(ExampleLibrary.OtherScene);
        await host.AddFileAsync(
            host.LibraryFolder + "/second/other.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene));
        BlockLinksAfterTheSetupCheck(host);

        var said = (await host.SyncLibraryAsync(alsoMonitor: true)).Summaries[^1];

        Assert.Equal(
            [(ExampleLibrary.OwnedScene, true), (ExampleLibrary.OtherScene, false)],
            host.Whisparr.Scenes.Select(scene => (Text(scene, "foreignId"), scene["monitored"]!.GetValue<bool>())));
        Assert.Equal(
            "1 scene added, 1 already in Whisparr, 1 monitored, 1 not monitored. "
                + $"Nothing under {host.LibraryFolder} was linked: Cove cannot write inside that library path.",
            said);
    }

    // The scene has its folder, and no link in it, because a link cannot leave the drive of its file.
    [Fact]
    public async Task ASceneWhoseFileIsOnAnotherDriveIsNotMonitored()
    {
        await using var host = await SyncedAsync();
        host.PutOnAnotherDevice(host.LibraryFolder + "/drive");
        host.Whisparr.Knows(ExampleLibrary.OtherScene);
        await host.AddFileAsync(
            host.LibraryFolder + "/drive/other.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene));

        await host.SyncLibraryAsync(alsoMonitor: true);

        Assert.Equal(
            [(ExampleLibrary.OwnedScene, true), (ExampleLibrary.OtherScene, false)],
            host.Whisparr.Scenes.Select(scene => (Text(scene, "foreignId"), scene["monitored"]!.GetValue<bool>())));
    }

    // The link is there, and Whisparr still records no file for the scene.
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

    // The reason that keeps the file from its folder is the one to say. The user meets the other
    // after it.
    [Fact]
    public async Task WhereNoFolderCanBeMadeInAPathWhisparrDoesNotSeeTheRunNamesTheFolderAlone()
    {
        await using var host = await SyncedAsync();
        var unseen = host.AddLibraryFolder("/not/a/root/folder");
        host.Whisparr.Knows(ExampleLibrary.OtherScene);
        await host.AddFileAsync(
            unseen + "/unseen/other.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene));
        WhisparrSyncHost.BlockLinksIn(unseen);

        var said = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.EndsWith(
            $"imported by Whisparr. Nothing under {unseen} was linked: Cove cannot write inside that library path.",
            said,
            StringComparison.Ordinal);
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
        Assert.Single(LinksIn(host, 0));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // One scene, which an earlier sync added at the first library folder. The clock stands two hours after
    // the files, because a link whose file changed within the hour is kept.
    private static async Task<WhisparrSyncHost> SyncedAsync(TimeProvider? clock = null)
    {
        var host = await WhisparrSyncHost.StartAsync(
            clock: clock ?? new MovableClock(DateTimeOffset.UtcNow.AddHours(2)));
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

    private static void BlockLinksAfterTheSetupCheck(WhisparrSyncHost host)
        => host.Whisparr.Arriving = sent =>
        {
            if (sent.Is(HttpMethod.Get, "qualityprofile"))
            {
                WhisparrSyncHost.BlockLinksIn(host.LibraryFolder);
            }

            return Task.CompletedTask;
        };

    // To the second library folder, as a copy to another drive does: the bytes are new there.
    private static async Task<string> MoveTheFileAsync(WhisparrSyncHost host)
    {
        await using (var db = host.NewContext())
        {
            await db.VideoFiles.Where(file => file.VideoId == 1).ExecuteDeleteAsync(Ct);
        }

        File.Delete(host.LibraryFolder + "/owned/scene.mp4");
        return await host.AddFileAsync(host.Configuration.CovePaths[1].Path + "/owned/scene.mp4", videoId: 1);
    }

    // To the second library folder, as a move on one drive does: the file stays the one it was.
    private static async Task<string> MoveTheFileOnItsDriveAsync(WhisparrSyncHost host)
    {
        var from = host.LibraryFolder + "/owned/scene.mp4";
        var to = host.Configuration.CovePaths[1].Path + "/owned/scene.mp4";
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Move(from, to);
        await host.Library.ForgetFileAsync(from);
        await host.Library.FileAsync(to, videoId: 1, new FileInfo(to).Length);
        return to;
    }

    private static void ForgetTheFile(WhisparrSyncHost host)
    {
        host.Whisparr.SceneFiles.Clear();
        host.Whisparr.Scenes[0]["hasFile"] = false;
        host.Whisparr.Scenes[0].Remove("movieFile");
    }

    private static IReadOnlyList<string> LinksIn(WhisparrSyncHost host, int library)
        => WhisparrSyncHost.LinksIn(host.Configuration.CovePaths[library].Path);

    private static string InWhisparr(WhisparrSyncHost host, string link)
        => Other + link[host.Configuration.CovePaths[1].Path.Length..];

    private static string Text(JsonNode row, string member) => row[member]!.GetValue<string>();
}
