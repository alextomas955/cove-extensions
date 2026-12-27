using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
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
    // second. Each of the two links would keep the other, and the space of the file, after its delete.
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
        await host.Library.ForgetFileAsync(file);
        await host.SyncLibraryAsync();

        Assert.Empty(LinksIn(host, 1));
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

    // The folder of the scene under the second spelling is the one its links are in.
    [Fact]
    public async Task ALibraryFolderCoveHasTwiceKeepsItsLinks()
    {
        await using var host = await SyncedAsync();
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

    // Cove cannot write in the library folder, so the file is handed over where it is. The setup check
    // passes before that, because a folder can be closed at any time.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhereNoFolderCanBeMadeOnlyASceneWithNoFileGetsItsOwn(bool hasFile)
    {
        await using var host = await SyncedAsync();
        var file = Assert.Single(host.Whisparr.SceneFiles)["path"]!.GetValue<string>();
        if (!hasFile)
        {
            ForgetTheFile(host);
        }

        BlockLinksAfterTheSetupCheck(host);

        await host.SyncLibraryAsync();

        Assert.Equal(hasFile ? [] : ["POST command"], host.Whisparr.Writes.Select(sent => sent.ToString()));
        Assert.Equal(
            hasFile ? file : WhisparrDouble.RootFolder + "/owned/scene.mp4",
            Text(host.Whisparr.Scenes[0]["movieFile"]!, "path"));
    }

    // Whisparr records one file for a scene, so a second import would replace the first.
    [Fact]
    public async Task WhereNoFolderCanBeMadeASceneGetsTheFileOfItsFirstFolderOnly()
    {
        await using var host = await SyncedAsync();
        ForgetTheFile(host);
        await host.AddFileAsync(host.LibraryFolder + "/second/scene.mp4", videoId: 1);
        host.Whisparr.Knows(ExampleLibrary.OtherScene);
        await host.AddFileAsync(
            host.LibraryFolder + "/second/other.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene));
        BlockLinksAfterTheSetupCheck(host);

        await host.SyncLibraryAsync();

        Assert.Equal(
            [WhisparrDouble.RootFolder + "/owned/scene.mp4", WhisparrDouble.RootFolder + "/second/other.mp4"],
            host.Whisparr.Writes
                .Where(sent => sent.Route == "command")
                .SelectMany(sent => sent.Json!["files"]!.AsArray())
                .Select(file => Text(file!, "path")));
    }

    // The reason that keeps the file from its folder is the one to say. The reader meets the other after it.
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
            ("PUT", false) => WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]"),
            _ => null,
        };

        await host.SyncLibraryAsync();

        var job = host.Jobs.GetAllJobs()[^1];
        Assert.Equal((JobStatus.Failed, said), (job.Status, job.Error));
        Assert.StartsWith("PUT movie/", Assert.Single(host.Whisparr.Writes).ToString(), StringComparison.Ordinal);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // One scene, which an earlier sync added at the first library folder. The clock stands two hours after
    // the files, because a link whose file changed within the hour is kept.
    private static async Task<WhisparrSyncHost> SyncedAsync()
    {
        var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(DateTimeOffset.UtcNow.AddHours(2)));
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
