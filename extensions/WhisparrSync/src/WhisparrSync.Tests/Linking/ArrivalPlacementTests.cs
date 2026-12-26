using Microsoft.EntityFrameworkCore;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Linking;

// Whisparr reports a file in the folder Cove keeps links in, where Cove's own scan does not look. What
// the delivery leaves is read off the disk and out of what Cove was asked to import.
public sealed class ArrivalPlacementTests
{
    private const string Name = "Scene.2026.mp4";

    [Fact]
    public async Task ADownloadOfASceneCoveHoldsGetsANameBesideTheFileOfThatScene()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        var download = await DownloadAsync(host, ExampleLibrary.OwnedScene);

        await DeliverAsync(host, ExampleLibrary.OwnedScene, download);

        Assert.Equal((library + "/owned/" + Name, (int?)1), Assert.Single(host.Scans.Imported));
        Assert.True(WhisparrSyncHost.IsOneFile(download, library + "/owned/" + Name));
    }

    [Fact]
    public async Task ADownloadOfASceneCoveDoesNotHoldGetsANameAtTheTopOfTheLibraryFolder()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        var download = await DownloadAsync(host, ExampleLibrary.OtherScene);

        await DeliverAsync(host, ExampleLibrary.OtherScene, download);

        Assert.Equal((library + "/" + Name, (int?)null), Assert.Single(host.Scans.Imported));
        Assert.True(WhisparrSyncHost.IsOneFile(download, library + "/" + Name));
    }

    // The folder the scene's file was in is gone, or its name now belongs to a file.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhereTheFolderOfTheSceneIsGoneTheDownloadGoesToTheTopOfTheLibraryFolder(bool nameIsTaken)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        var download = await DownloadAsync(host, ExampleLibrary.OwnedScene);
        Directory.Delete(library + "/owned", recursive: true);
        if (nameIsTaken)
        {
            await File.WriteAllTextAsync(library + "/owned", "in the way", Ct);
        }

        await DeliverAsync(host, ExampleLibrary.OwnedScene, download);

        Assert.Equal((library + "/" + Name, (int?)1), Assert.Single(host.Scans.Imported));
        Assert.True(WhisparrSyncHost.IsOneFile(download, library + "/" + Name));
    }

    [Fact]
    public async Task WhereTheFolderOfTheSceneIsOnAnotherDeviceTheDownloadIsNotCopiedThere()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        host.PutOnAnotherDevice(library + "/drive");
        var scene = await host.Library.SceneAsync(ExampleLibrary.OtherScene);
        await host.AddFileAsync(library + "/drive/scene.mp4", scene);
        var download = await DownloadAsync(host, ExampleLibrary.OtherScene);

        await DeliverAsync(host, ExampleLibrary.OtherScene, download);

        Assert.Equal((library + "/" + Name, (int?)scene), Assert.Single(host.Scans.Imported));
        Assert.True(WhisparrSyncHost.IsOneFile(download, library + "/" + Name));
        Assert.False(File.Exists(library + "/drive/" + Name));
    }

    [Fact]
    public async Task WhereTheOnlyFileOfTheSceneIsInTheFolderForLinksTheDownloadGoesToTheTopOfTheLibraryFolder()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        var scene = await host.Library.SceneAsync(ExampleLibrary.OtherScene);
        await host.AddFileAsync($"{library}/.wsync/{ExampleLibrary.OtherScene}/Earlier.mp4", scene);
        var download = await DownloadAsync(host, ExampleLibrary.OtherScene);

        await DeliverAsync(host, ExampleLibrary.OtherScene, download);

        Assert.Equal((library + "/" + Name, (int?)scene), Assert.Single(host.Scans.Imported));
    }

    // The first delivery named the file and Cove lost its row since, so only the disk says that the
    // name holds the download already.
    [Fact]
    public async Task ADownloadThatHasItsNameAlreadyGetsNoSecondOne()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        var download = await DownloadAsync(host, ExampleLibrary.OwnedScene);
        await DeliverAsync(host, ExampleLibrary.OwnedScene, download);
        await host.Library.ForgetFileAsync(library + "/owned/" + Name);
        var files = FilesIn(library);

        await DeliverAsync(host, ExampleLibrary.OwnedScene, download);

        Assert.Equal(files, FilesIn(library));
        Assert.Equal(
            [library + "/owned/" + Name, library + "/owned/" + Name], host.Scans.Imported.Select(one => one.Path));
    }

    [Fact]
    public async Task WhereAnotherFileHasTheNameTheDownloadGetsItsOwnInTheSameFolderAndKeepsItOnASecondDelivery()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        await File.WriteAllTextAsync(library + "/owned/" + Name, "the earlier download", Ct);
        var download = await DownloadAsync(host, ExampleLibrary.OwnedScene);

        await DeliverAsync(host, ExampleLibrary.OwnedScene, download);

        var placed = Assert.Single(host.Scans.Imported).Path;
        Assert.Matches(@"/owned/Scene\.2026 \([0-9a-f]+-[0-9a-f]+\)\.mp4$", placed);
        Assert.True(WhisparrSyncHost.IsOneFile(download, placed));
        Assert.Equal("the earlier download", await File.ReadAllTextAsync(library + "/owned/" + Name, Ct));

        await host.Library.ForgetFileAsync(placed);
        var files = FilesIn(library);
        await DeliverAsync(host, ExampleLibrary.OwnedScene, download);

        Assert.Equal(files, FilesIn(library));
        Assert.Equal([placed, placed], host.Scans.Imported.Select(one => one.Path));
    }

    [Fact]
    public async Task WhereOtherFilesHaveBothNamesNothingIsImportedOrOverwrittenAndTheDownloadStays()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        await File.WriteAllTextAsync(library + "/owned/" + Name, "the earlier download", Ct);
        var download = await DownloadAsync(host, ExampleLibrary.OwnedScene);
        await DeliverAsync(host, ExampleLibrary.OwnedScene, download);
        var ownName = Assert.Single(host.Scans.Imported).Path;
        await host.Library.ForgetFileAsync(ownName);
        File.Delete(ownName);
        await File.WriteAllTextAsync(ownName, "a file of the reader", Ct);
        var files = FilesIn(library);

        await DeliverAsync(host, ExampleLibrary.OwnedScene, download);

        Assert.Single(host.Scans.Imported);
        Assert.Equal(files, FilesIn(library));
        Assert.Equal("a file of the reader", await File.ReadAllTextAsync(ownName, Ct));
        Assert.Equal(
            ImportRefusalCause.NotPlacedInLibrary,
            Assert.Single(await host.RefusedAsync()).Cause);
    }

    // Imported where it is, the file would be in a folder that Cove's scan does not look in.
    [Fact]
    public async Task ADownloadThatNoFolderCanBeGivenIsListedAndNotImported()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var download = await DownloadAsync(host, ExampleLibrary.OwnedScene);
        WhisparrSyncHost.UseUpTheNamesOf(download);

        await DeliverAsync(host, ExampleLibrary.OwnedScene, download);

        Assert.Empty(host.Scans.Imported);
        Assert.True(File.Exists(download));
        Assert.Equal(
            ImportRefusalCause.NotPlacedInLibrary,
            Assert.Single(await host.RefusedAsync()).Cause);
    }

    // Whisparr imports the link it was given and reports it like a download. Cove holds that file under
    // the reader's own name, whichever scene Whisparr has put it with.
    [Theory]
    [InlineData(ExampleLibrary.OwnedScene)]
    [InlineData(ExampleLibrary.OtherScene)]
    public async Task ALinkCoveMadeIsNeitherImportedNorNamedAgainNorRefused(string scene)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        var link = await LinkAsync(host);
        var files = FilesIn(library);

        await DeliverAsync(host, scene, link);

        Assert.Empty(host.Scans.Imported);
        Assert.Equal(files, FilesIn(library));
        Assert.Empty(await host.RefusedAsync());
    }

    [Fact]
    public async Task AFileThatHasTheLinkNameOfAnotherFileIsADownload()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        var name = Path.GetFileName(await LinkAsync(host));
        var download = await DownloadAsync(host, ExampleLibrary.OtherScene, name);

        await DeliverAsync(host, ExampleLibrary.OtherScene, download);

        Assert.Equal(library + "/" + name, Assert.Single(host.Scans.Imported).Path);
    }

    // A file the reader named that way, and any file Whisparr puts straight into the library.
    [Fact]
    public async Task AFileOutsideTheFolderForLinksIsImportedWhereItIsWhateverItsName()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        var library = host.LibraryFolder;
        var name = Path.GetFileName(await LinkAsync(host));
        var moved = library + "/named/" + name;
        Directory.CreateDirectory(library + "/named");
        File.Move(library + "/owned/scene.mp4", moved);
        var files = FilesIn(library);

        await DeliverAsync(host, ExampleLibrary.OtherScene, moved);

        Assert.Equal(moved, Assert.Single(host.Scans.Imported).Path);
        Assert.Equal(files, FilesIn(library));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<string> DownloadAsync(WhisparrSyncHost host, string scene, string name = Name)
    {
        var folder = $"{host.LibraryFolder}/{TreePathGuard.TreeFolder}/{scene}";
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(folder + "/" + name, "an invented download", Ct);
        return folder + "/" + name;
    }

    private static Task DeliverAsync(WhisparrSyncHost host, string scene, string file)
        => host.DeliverTakenAsync(host.Whisparr.Reports(
            scene,
            WhisparrDouble.RootFolder + file[host.LibraryFolder.Length..],
            new FileInfo(file).Length,
            DateTimeOffset.UtcNow));

    private static async Task<string> LinkAsync(WhisparrSyncHost host)
    {
        await host.LinkEntityAsync();
        return Assert.Single(WhisparrSyncHost.LinksIn(host.LibraryFolder));
    }

    private static List<string> FilesIn(string folder)
        => [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
}
