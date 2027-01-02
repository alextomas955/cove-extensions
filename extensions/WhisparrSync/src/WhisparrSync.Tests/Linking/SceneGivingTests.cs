using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

// Over a library folder on this disk. The double copies a file that it imports from outside the folder of
// its scene, as Whisparr does, so a library with no further file was given safely.
public sealed class SceneGivingTests
{
    private const string Owned = WhisparrDouble.RootFolder + "/owned/scene.mp4";

    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task WhisparrUsesTheFileWhereCoveHasItAndTheLibraryStaysAsItWas(string kind)
    {
        await using var host = await StartAsync();
        var scene = Number(host.Whisparr.Scenes[0], "id");
        var before = FilesIn(host);

        Assert.Equal("1 file linked.", await LinkAsync(host, kind));

        Assert.Equal([$"PUT movie/{scene}", "POST command"], Writes(host));
        Assert.Equal(WhisparrDouble.RootFolder + "/owned", FolderOf(host.Whisparr.Scenes[0]));
        var command = host.Whisparr.Writes[1].Json!;
        Assert.Equal(
            ("ManualImport", "copy"), (command["name"]!.GetValue<string>(), command["importMode"]!.GetValue<string>()));
        var file = Assert.Single(HandedOver(host));
        Assert.Equal((scene, Owned), (Number(file, "movieId"), file["path"]!.GetValue<string>()));
        Assert.Equal([Owned], Recorded(host));
        Assert.Equal(before, FilesIn(host));
    }

    [Fact]
    public async Task ALaterRunSendsNothing()
    {
        await using var host = await LinkedAsync();

        Assert.Equal("1 file linked.", await LinkAsync(host));

        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task AFileThatWasRenamedIsFoundByWhisparrAndNotImportedAgain()
    {
        await using var host = await LinkedAsync();
        await MoveAsync(host, "/owned/renamed.mp4");

        Assert.Equal("1 file linked.", await LinkAsync(host));

        Assert.Equal(["RescanMovie"], Commands(host));
        Assert.Equal([WhisparrDouble.RootFolder + "/owned/renamed.mp4"], Recorded(host));
    }

    [Fact]
    public async Task AFileThatMovedToAnotherFolderTakesItsSceneWithIt()
    {
        await using var host = await LinkedAsync();
        await MoveAsync(host, "/elsewhere/scene.mp4");

        Assert.Equal("1 file linked.", await LinkAsync(host));

        Assert.DoesNotContain("ManualImport", Commands(host));
        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/scene.mp4"], Recorded(host));
    }

    [Fact]
    public async Task AFileThatMovedUnderAnotherNameIsImportedInItsNewFolder()
    {
        await using var host = await LinkedAsync();
        await MoveAsync(host, "/elsewhere/renamed.mp4");

        Assert.Equal("1 file linked.", await LinkAsync(host));

        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/renamed.mp4"], Recorded(host));
        Assert.True(File.Exists(host.LibraryFolder + "/elsewhere/renamed.mp4"));
    }

    // A tool that converts a video writes the new file over the old one.
    [Fact]
    public async Task ANewFileUnderTheSameNameNeedsNoRequest()
    {
        await using var host = await LinkedAsync();
        await File.WriteAllTextAsync(host.LibraryFolder + "/owned/scene.mp4", "converted", Ct);

        Assert.Equal("1 file linked.", await LinkAsync(host));

        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task OfTwoFilesInTwoFoldersWhisparrGetsTheNewestAndKeepsTheOneItHas()
    {
        await using var host = await StartAsync();
        await host.AddFileAsync(host.LibraryFolder + "/elsewhere/scene.mp4", videoId: 1);
        await LinkAsync(host);
        Assert.Equal([WhisparrDouble.RootFolder + "/elsewhere/scene.mp4"], Recorded(host));
        await host.AddFileAsync(host.LibraryFolder + "/newest/scene.mp4", videoId: 1);
        host.Whisparr.Forget();

        Assert.Equal("1 file linked.", await LinkAsync(host));

        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task ScenesWhoseFilesShareAFolderEachKeepTheirOwnFile()
    {
        await using var host = await StartAsync();
        await host.AddFileAsync(
            host.LibraryFolder + "/owned/other.mp4", await host.Library.SceneAsync(ExampleLibrary.OtherScene, studioId: 1));

        Assert.Equal("2 files linked.", await LinkAsync(host));

        Assert.Equal([WhisparrDouble.RootFolder + "/owned/other.mp4", Owned], Recorded(host));
        Assert.Equal(
            [Owned], host.Whisparr.Scenes.Take(1).Select(scene => scene["movieFile"]!["path"]!.GetValue<string>()));
    }

    // Whisparr puts such a title in a folder that no setup check reads, and can delete that folder with it.
    [Fact]
    public async Task ATitleOfAnotherTypeWithTheIdOfTheSceneIsGivenNoFile()
    {
        await using var host = await StartAsync();
        host.Whisparr.Scenes[0]["itemType"] = "jav";

        Assert.Equal("0 files linked, 1 scene not confirmed by Whisparr.", await LinkAsync(host));

        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr would put a copy of the file in the other folder.
    [Fact]
    public async Task NoFileIsImportedWhereWhisparrAnswersAnotherFolderThanTheOneOfTheFile()
    {
        await using var host = await StartAsync();
        host.Whisparr.AnsweringAfter = sent =>
        {
            if (sent.Method != HttpMethod.Put)
            {
                return null;
            }

            host.Whisparr.Scenes[0]["path"] = WhisparrDouble.RootFolder + "/elsewhere";
            return WhisparrDouble.Json(HttpStatusCode.Accepted, host.Whisparr.Scenes[0].ToJsonString());
        };

        Assert.Equal("0 files linked, 1 scene refused by Whisparr.", await LinkAsync(host));

        Assert.Empty(HandedOver(host));
        Assert.True(File.Exists(host.LibraryFolder + "/owned/scene.mp4"));
    }

    [Fact]
    public async Task ARecordOfAFileThatIsNotTheOneInCoveIsReplaced()
    {
        await using var host = await StartAsync();
        var scene = host.Whisparr.Scenes[0];
        host.Whisparr.HoldsFile(scene, FolderOf(scene) + "/an-earlier-file.mp4", size: 7);

        await LinkAsync(host);

        Assert.Equal([Owned], Recorded(host));
    }

    [Fact]
    public async Task ADownloadInAnotherFolderOfWhisparrStaysOnDiskWhenWhisparrGetsTheFileInCove()
    {
        await using var host = await StartAsync();
        var scene = host.Whisparr.Scenes[0];
        var earlier = FolderOf(scene) + "/an-earlier-file.mp4";
        var real = host.LibraryFolder + earlier[WhisparrDouble.RootFolder.Length..];
        Directory.CreateDirectory(Path.GetDirectoryName(real)!);
        await File.WriteAllTextAsync(real, "earlier", TestContext.Current.CancellationToken);
        host.Whisparr.HoldsFile(scene, earlier, size: 7);

        await LinkAsync(host);

        Assert.Equal([Owned], Recorded(host));
        Assert.True(File.Exists(real));
    }

    [Fact]
    public async Task NothingIsImportedWhileWhatWhisparrRecordsIsNotRead()
    {
        await using var host = await LinkedAsync();
        await MoveAsync(host, "/elsewhere/renamed.mp4");
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "moviefile") ? WhisparrDouble.Error() : null;

        Assert.Equal(
            "0 files linked, 1 scene not confirmed by Whisparr.", await LinkAsync(host));

        Assert.Empty(HandedOver(host));
    }

    // Compared letter by letter, each run would move the scene again.
    [Theory]
    [InlineData("with backslashes")]
    [InlineData("with a slash at the end")]
    public async Task ASceneRecordedInItsFolderUnderAnotherSpellingIsNotMovedAgain(string spelled)
    {
        await using var host = await LinkedAsync();
        var folder = FolderOf(host.Whisparr.Scenes[0]);
        host.Whisparr.Scenes[0]["path"] = spelled switch
        {
            "with backslashes" => folder.Replace('/', '\\'),
            _ => folder + "/",
        };

        Assert.Equal("1 file linked.", await LinkAsync(host));

        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task ASceneWhoseFolderWhisparrDoesNotSayIsNotMovedAndGetsNoFile()
    {
        await using var host = await StartAsync();
        host.Whisparr.Scenes[0].Remove("path");

        Assert.Equal("0 files linked, 1 scene not confirmed by Whisparr.", await LinkAsync(host));

        Assert.Empty(host.Whisparr.Writes);
    }

    [Fact]
    public async Task AFileThatIsNotOnTheDiskIsNotLinkedAndTheRunSaysSo()
    {
        await using var host = await StartAsync();
        File.Delete(host.LibraryFolder + "/owned/scene.mp4");

        Assert.Equal("Some files were not linked, because they are not on disk.", await LinkAsync(host));

        Assert.Empty(host.Whisparr.Writes);
    }

    // Whisparr refuses a scene whose folder is a root folder.
    [Fact]
    public async Task AFileDirectlyInARootFolderIsNotLinkedAndTheRunSaysWhatToDo()
    {
        await using var host = await StartAsync();
        await MoveAsync(host, "/scene.mp4");

        Assert.Equal(
            "Some files were not linked, because they are directly in a Whisparr root folder. Move the files in a root "
                + "folder into a subfolder.",
            await LinkAsync(host));

        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData("PUT", 0, "0 files linked, 1 scene refused by Whisparr.")]
    [InlineData("POST", 1, "0 files linked, 1 file refused by Whisparr.")]
    public async Task AWriteWhisparrRefusesIsReportedAsWorkLeftUndone(string refused, int imports, string said)
    {
        await using var host = await StartAsync();
        host.Whisparr.Answering = sent =>
            sent.Method.Method == refused && !sent.Route.EndsWith("list", StringComparison.Ordinal)
                ? WhisparrDouble.Json(HttpStatusCode.BadRequest, "[]")
                : null;

        var progress = await host.LinkEntityAsync();

        Assert.Equal(said, progress.Summaries[^1]);
        Assert.Equal(JobUnitOutcome.Failed, Assert.Single(progress.Units).Outcome);
        Assert.Equal(imports, HandedOver(host).Count());
    }

    // A file sent with an unknown quality would be stored as one below every profile, and Whisparr would then
    // replace it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFileWhisparrReadNoQualityForIsNotSentAndTheRunSaysWhy(bool unknown)
    {
        await using var host = await StartAsync();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "manualimport")
            ? WhisparrDouble.Json(HttpStatusCode.OK, Unread(sent.Query("folder")!, unknown))
            : null;

        Assert.Equal(
            "Some files were not linked, because Whisparr gave no quality for them.", await LinkAsync(host));

        Assert.Empty(HandedOver(host));
    }

    // The run never adds a scene, so a scope that left it out stays in force.
    [Fact]
    public async Task ASceneWhisparrDoesNotHaveIsNotAdded()
    {
        await using var host = await StartAsync(held: false);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);

        Assert.Equal(
            "Some files were not linked, because Whisparr does not have their scenes.", await LinkAsync(host));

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

    private static async Task<WhisparrSyncHost> LinkedAsync()
    {
        var host = await StartAsync();
        await LinkAsync(host);
        host.Whisparr.Forget();
        return host;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<string> LinkAsync(WhisparrSyncHost host, string kind = "studio")
        => (await host.LinkEntityAsync(kind)).Summaries[^1];

    private static async Task MoveAsync(WhisparrSyncHost host, string to)
    {
        var from = host.LibraryFolder + "/owned/scene.mp4";
        to = host.LibraryFolder + to;
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Move(from, to);
        await host.Library.ForgetFileAsync(from);
        await host.Library.FileAsync(to, videoId: 1, new FileInfo(to).Length);
    }

    private static IReadOnlyList<string> FilesIn(WhisparrSyncHost host)
        => [.. Directory.EnumerateFileSystemEntries(host.LibraryFolder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)];

    private static string FolderOf(JsonObject scene) => scene["path"]!.GetValue<string>();

    private static IEnumerable<string> Recorded(WhisparrSyncHost host)
        => host.Whisparr.SceneFiles.Select(file => file["path"]!.GetValue<string>()).Order(StringComparer.Ordinal);

    private static IEnumerable<string> Writes(WhisparrSyncHost host)
        => host.Whisparr.Writes.Select(sent => sent.ToString());

    private static IEnumerable<string> Commands(WhisparrSyncHost host)
        => host.Whisparr.Writes.Where(sent => sent.Route == "command")
            .Select(sent => sent.Json!["name"]!.GetValue<string>());

    private static IEnumerable<JsonObject> HandedOver(WhisparrSyncHost host)
        => host.Whisparr.Writes
            .Where(sent => sent.Route == "command" && sent.Json!["name"]!.GetValue<string>() == "ManualImport")
            .SelectMany(sent => sent.Json!["files"]!.AsArray())
            .OfType<JsonObject>();

    private static int Number(JsonObject row, string member) => row[member]!.GetValue<int>();

    private static string Unread(string path, bool unknown)
    {
        var row = new JsonObject { ["path"] = path };
        if (unknown)
        {
            row["quality"] = new JsonObject { ["quality"] = new JsonObject { ["id"] = 0, ["name"] = "Unknown" } };
            row["languages"] = new JsonArray(new JsonObject { ["id"] = 0, ["name"] = "Unknown" });
        }

        return new JsonArray(row).ToJsonString();
    }
}
