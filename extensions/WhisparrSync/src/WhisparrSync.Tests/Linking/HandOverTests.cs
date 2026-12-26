using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

// What "Link my files" hands to Whisparr for a scene Whisparr holds, over a library folder on this
// disk. Whisparr deletes its record of a file it is handed again and imports it anew, so a file it
// records already is left alone.
public sealed class HandOverTests
{
    private const string Downloaded = "/Studio - Title WEBDL-1080p.mp4";

    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task ASceneIsMovedToItsOwnFolderAndItsFileIsImportedForThatScene(string kind)
    {
        await using var host = await StartAsync();
        var scene = Number(host.Whisparr.Scenes[0], "id");

        var said = await LinkAsync(host, kind);

        Assert.Equal("1 folder created, 1 file linked, 1 imported by Whisparr.", said);
        Assert.Equal([$"PUT movie/{scene}", "POST command"], host.Whisparr.Writes.Select(sent => sent.ToString()));
        var link = InWhisparr(host, Assert.Single(LinksIn(host)));
        Assert.Equal(link[..link.LastIndexOf('/')], host.Whisparr.Writes[0].Json!["path"]!.GetValue<string>());
        var file = Assert.Single(HandedOver(host));
        Assert.Equal((scene, link), (Number(file, "movieId"), file["path"]!.GetValue<string>()));
    }

    // The folder also holds what Whisparr puts there itself. Only a name Cove made is handed over.
    [Fact]
    public async Task ALaterRunHandsOverOnlyAFileWhisparrNoLongerRecords()
    {
        await using var host = await StartAsync();
        await LinkAsync(host);
        var link = Assert.Single(LinksIn(host));
        host.Whisparr.Forget();

        Assert.Equal("1 file linked, 1 imported by Whisparr.", await LinkAsync(host));
        Assert.Empty(host.Whisparr.Writes);

        await File.WriteAllTextAsync(FolderOf(link) + "/movie.nfo", "", Ct);
        await File.WriteAllTextAsync(FolderOf(link) + Downloaded, "another file", Ct);
        host.Whisparr.SceneFiles.Clear();
        host.Whisparr.Scenes[0]["hasFile"] = false;
        host.Whisparr.Scenes[0].Remove("movieFile");
        await LinkAsync(host);

        Assert.Equal(["POST command"], host.Whisparr.Writes.Select(sent => sent.ToString()));
        Assert.Equal([InWhisparr(host, link)], PathsHandedOver(host));
    }

    [Fact]
    public async Task EveryFileOnRecordForASceneIsCountedAndNoneIsHandedOverAgain()
    {
        await using var host = await StartAsync();
        await host.AddFileAsync(host.LibraryFolder + "/elsewhere/scene.mp4", videoId: 1);
        Assert.Equal("1 folder created, 2 files linked, 2 imported by Whisparr.", await LinkAsync(host));
        Records(host, [.. LinksIn(host)]);
        host.Whisparr.Forget();

        Assert.Equal("2 files linked, 2 imported by Whisparr.", await LinkAsync(host));
        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr names a file it downloaded itself, and Cove makes its own link to that file beside it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADownloadWhisparrRecordsKeepsItsPlace(bool withASecondFile)
    {
        await using var host = await StartAsync();
        await LinkAsync(host);
        var link = Assert.Single(LinksIn(host));
        File.Move(link, FolderOf(link) + Downloaded);
        Records(host, FolderOf(link) + Downloaded);
        if (withASecondFile)
        {
            await host.AddFileAsync(host.LibraryFolder + "/elsewhere/scene.mp4", videoId: 1);
        }

        host.Whisparr.Forget();

        var said = await LinkAsync(host);

        Assert.EndsWith(" 1 imported by Whisparr.", said, StringComparison.Ordinal);
        Assert.Equal(withASecondFile ? 3 : 2, LinksIn(host).Count);
        Assert.Empty(host.Whisparr.Writes);
    }

    // The old name is still in the folder, so Whisparr goes on recording it beside the new one.
    [Fact]
    public async Task AFileTheReaderReplacedIsHandedOverOnce()
    {
        await using var host = await StartAsync();
        await LinkAsync(host);
        var old = Assert.Single(LinksIn(host));
        await ReplaceTheFileAsync(host);
        host.Whisparr.Forget();

        await LinkAsync(host);

        var replaced = Assert.Single(LinksIn(host), link => link != old);
        Assert.Equal([InWhisparr(host, replaced)], PathsHandedOver(host));

        Records(host, replaced, old);
        host.Whisparr.Forget();
        await LinkAsync(host);

        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task AReplacedFileIsNotHandedOverWhileWhatWhisparrRecordsIsNotRead()
    {
        await using var host = await StartAsync();
        await LinkAsync(host);
        await ReplaceTheFileAsync(host);
        host.Whisparr.Forget();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "moviefile")
            ? WhisparrDouble.Error()
            : null;

        var said = await LinkAsync(host);

        Assert.Equal(
            "1 file linked, 0 imported by Whisparr. Some files were not imported: Whisparr gave no quality for "
                + "them.",
            said);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task AFileWhisparrRecordsUnderAnotherNameIsReplacedByTheLinkedOne()
    {
        await using var host = await StartAsync();
        var scene = host.Whisparr.Scenes[0];
        host.Whisparr.HoldsFile(scene, scene["path"]!.GetValue<string>() + "/an-earlier-file.mp4", size: 7);

        await LinkAsync(host);

        Assert.Equal(
            InWhisparr(host, Assert.Single(LinksIn(host))),
            Assert.Single(host.Whisparr.SceneFiles)["path"]!.GetValue<string>());
    }

    // Whisparr answers its own spelling of the folder. Compared letter by letter, each run would move the
    // scene again.
    [Theory]
    [InlineData("in capitals")]
    [InlineData("with backslashes")]
    [InlineData("with a slash at the end")]
    public async Task ASceneRecordedInItsFolderUnderAnotherSpellingIsNotMovedAgain(string spelled)
    {
        await using var host = await StartAsync();
        await LinkAsync(host);
        var folder = host.Whisparr.Scenes[0]["path"]!.GetValue<string>();
        host.Whisparr.Scenes[0]["path"] = spelled switch
        {
            "in capitals" => folder.ToUpperInvariant(),
            "with backslashes" => folder.Replace('/', '\\'),
            _ => folder + "/",
        };
        host.Whisparr.Forget();

        Assert.Equal("1 file linked, 1 imported by Whisparr.", await LinkAsync(host));
        Assert.Empty(host.Whisparr.Writes);
    }

    // The name says nothing about the folder: Whisparr rewrites its record at a move without a look at the
    // file, so the file is handed over after it.
    [Fact]
    public async Task ASceneMovedBackToItsFolderGetsItsFileThoughWhisparrRecordedOneOfThatName()
    {
        await using var host = await StartAsync();
        await LinkAsync(host);
        var link = InWhisparr(host, Assert.Single(LinksIn(host)));
        var elsewhere = WhisparrDouble.RootFolder + "/elsewhere";
        host.Whisparr.Scenes[0]["path"] = elsewhere;
        host.Whisparr.Scenes[0]["movieFile"]!["path"] = elsewhere + link[link.LastIndexOf('/')..];
        host.Whisparr.Forget();

        await LinkAsync(host);

        Assert.Equal([link], PathsHandedOver(host));
    }

    // Its file could be copied rather than linked, so it gets none.
    [Fact]
    public async Task ASceneWhoseFolderWhisparrDoesNotSayIsNotMovedAndGetsNoFile()
    {
        await using var host = await StartAsync();
        host.Whisparr.Scenes[0].Remove("path");

        Assert.Equal(
            "1 folder created, 1 file linked, 0 imported by Whisparr, 1 folder refused.", await LinkAsync(host));
        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr drops its record of the scene's file when the folder it is moved to holds none.
    [Fact]
    public async Task ASceneIsNotMovedToAFolderItsFileCouldNotBeLinkedInto()
    {
        await using var host = await StartAsync();
        File.Delete(host.LibraryFolder + "/owned/scene.mp4");

        var said = await LinkAsync(host);

        Assert.Equal(
            "1 folder created, 0 imported by Whisparr. Some files were not linked: Cove could not create a "
                + "hard link to them. Give the account Cove runs as write access to those files.",
            said);
        Assert.Empty(host.Whisparr.Writes);
    }

    // A scene left where it was would have its file copied rather than linked, so nothing follows a
    // refused move.
    [Theory]
    [InlineData("PUT", 0, "1 folder created, 1 file linked, 0 imported by Whisparr, 1 folder refused.")]
    [InlineData("POST", 1, "1 folder created, 1 file linked, 0 imported by Whisparr, 1 folder refused, 1 not imported.")]
    public async Task AWriteWhisparrRefusesIsReportedAsWorkLeftUndone(string refused, int imports, string said)
    {
        await using var host = await StartAsync();
        host.Whisparr.Answering = sent => sent.Method.Method == refused && !sent.Route.EndsWith("list", StringComparison.Ordinal)
            ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
            : null;

        var progress = await host.LinkEntityAsync();

        Assert.Equal(said, progress.Summaries[^1]);
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.Equal(imports, HandedOver(host).Count());
    }

    // The run never adds a scene, so a scope that left it out stays in force.
    [Fact]
    public async Task ASceneWhisparrDoesNotHaveGetsNoFolderAndIsNotAdded()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);

        Assert.Equal(
            "Some files were not linked. Whisparr does not have their scenes.", await LinkAsync(host));
        Assert.Empty(LinksIn(host));
        Assert.Empty(host.Whisparr.Writes);
    }

    // Performers are left alone here. PerformerListingTests is about them.
    private static async Task<WhisparrSyncHost> StartAsync(bool held = true)
    {
        var host = await ExampleLibrary.StartAsync(held);
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with
        {
            PerformersInWhisparr = PerformersInWhisparr.HiddenByWhisparr,
        });
        await host.HoldSetupAsync();
        return host;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<string> LinkAsync(WhisparrSyncHost host, string kind = "studio")
        => (await host.LinkEntityAsync(kind)).Summaries[^1];

    private static async Task ReplaceTheFileAsync(WhisparrSyncHost host)
    {
        File.Delete(host.LibraryFolder + "/owned/scene.mp4");
        await using (var db = host.NewContext())
        {
            await db.VideoFiles.Where(file => file.VideoId == 1).ExecuteDeleteAsync(Ct);
        }

        await host.AddFileAsync(host.LibraryFolder + "/owned/replaced.mp4", videoId: 1);
    }

    // The scene's own row names one file, and the list of its files names them all.
    private static void Records(WhisparrSyncHost host, params string[] files)
    {
        var records = files
            .Select(file => host.Whisparr.HoldsFile(
                host.Whisparr.Scenes[0], InWhisparr(host, file), new FileInfo(file).Length))
            .ToList();
        host.Whisparr.SceneFiles.Clear();
        host.Whisparr.SceneFiles.AddRange(records);
    }

    private static List<string> LinksIn(WhisparrSyncHost host)
        => WhisparrSyncHost.LinksIn(host.LibraryFolder).Where(link => link.EndsWith(".mp4", StringComparison.Ordinal))
            .ToList();

    private static string FolderOf(string link) => link[..link.LastIndexOf('/')];

    private static string InWhisparr(WhisparrSyncHost host, string link)
        => WhisparrDouble.RootFolder + link[host.LibraryFolder.Length..];

    private static IEnumerable<JsonObject> HandedOver(WhisparrSyncHost host)
        => host.Whisparr.Writes
            .Where(sent => sent.Route == "command" && sent.Json!["name"]!.GetValue<string>() == "ManualImport")
            .SelectMany(sent => sent.Json!["files"]!.AsArray())
            .OfType<JsonObject>();

    private static IEnumerable<string> PathsHandedOver(WhisparrSyncHost host)
        => HandedOver(host).Select(file => file["path"]!.GetValue<string>());

    private static int Number(JsonObject row, string member) => row[member]!.GetValue<int>();
}
