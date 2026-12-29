using Cove.Core.Entities;
using Cove.Core.Interfaces;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// The library folder is a real one.
public sealed class ImportArrivalTests
{
    private const string Root = WhisparrDouble.RootFolder;

    private const string Scene = ExampleLibrary.OtherScene;

    private const string InTheTree = "/.wsync/" + Scene + "/Scene.2026.mp4";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Whisparr goes on recording the file where it put it, so that name has to stay. Whisparr's root
    // folder can also be a folder inside the library, with the tree beside it.
    [Theory]
    [InlineData(Root)]
    [InlineData(Root + "/per-studio")]
    public async Task ADownloadInTheTreeGetsItsOwnNameInTheLibraryAndKeepsTheOneWhisparrGaveIt(string rootFolder)
    {
        await using var host = await StartAsync(rootFolder);
        var folder = host.LibraryFolder;

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + InTheTree, Now));

        Assert.Equal([folder + "/Scene.2026.mp4"], await PathsAsync(host));
        Assert.True(WhisparrSyncHost.IsOneFile(folder + InTheTree, folder + "/Scene.2026.mp4"));
        Assert.Empty(await host.RefusedAsync());
    }

    private const string InANestedRoot = "/per-studio/Studio/Scene.2026.mp4";

    // The other file has the path that is left without the name of the root folder. Where the two programs
    // have two paths to the library, the user has entered Whisparr's.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ADownloadInARootFolderInsideTheLibraryIsTakenOnlyWhereWhisparrPutIt(
        bool onOnePath, bool isStillThere)
    {
        await using var host = await StartAsync();
        var folder = host.LibraryFolder;
        var inWhisparr = onOnePath ? folder : Root;
        host.Whisparr.Mount(inWhisparr, folder);
        MoveTheRootFolder(host, inWhisparr + "/per-studio");
        if (!onOnePath)
        {
            await host.PutAsync<FolderMappingSaveResult>(
                "addressing/folder-mappings", new { coveRoot = folder, instancePath = Root });
        }

        var delivery = host.Whisparr.Downloads(Scene, inWhisparr + InANestedRoot, Now, "one content");
        Directory.CreateDirectory(folder + "/Studio");
        await File.WriteAllTextAsync(folder + "/Studio/Scene.2026.mp4", "one content", Ct);
        if (!isStillThere)
        {
            File.Delete(folder + InANestedRoot);
        }

        await host.DeliverTakenAsync(delivery);

        Assert.Equal(isStillThere ? [folder + InANestedRoot] : [], await PathsAsync(host));
        Assert.Equal(
            isStillThere ? [] : [ImportRefusalCause.NotFoundUnderAnyRoot],
            (await host.RefusedAsync()).Select(refused => refused.Cause));
    }

    // Cove has scanned no video that Whisparr could be asked about.
    [Fact]
    public async Task TheFirstFileOfALibraryIsTakenInANestedRootFolderWhereBothProgramsUseOnePath()
    {
        await using var host = await StartAsync();
        var folder = host.LibraryFolder;
        await host.Library.ForgetFileAsync(folder + "/held/scene.mp4");
        host.Whisparr.Mount(folder, folder);
        MoveTheRootFolder(host, folder + "/per-studio");

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, folder + InANestedRoot, Now));

        Assert.Equal([folder + InANestedRoot], await PathsAsync(host));
        Assert.Empty(await host.RefusedAsync());
    }

    // Cove has scanned no video in the new library path, so its path in Whisparr is not known yet. The path
    // around it in Whisparr is.
    [Fact]
    public async Task TheFirstFileOfANewLibraryPathIsTakenWhereWhisparrHasItInsideAnotherOne()
    {
        await using var host = await StartAsync();
        var added = host.AddLibraryFolder(Root + "/new");
        MoveTheRootFolder(host, Root + "/new");
        await host.PutAsync<FolderMappingSaveResult>(
            "addressing/folder-mappings", new { coveRoot = host.LibraryFolder, instancePath = Root });

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + "/new/Studio/Scene.2026.mp4", Now));

        Assert.Equal([added + "/Studio/Scene.2026.mp4"], await PathsAsync(host));
        Assert.Empty(await host.RefusedAsync());
    }

    [Fact]
    public async Task ADownloadIsTakenWhereWhisparrSpellsAFolderOfALibraryPathInAnotherCase()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "one folder has two spellings only on Windows");
        await using var host = await StartAsync();
        var folder = host.LibraryFolder;
        await host.Library.ForgetFileAsync(folder + "/held/scene.mp4");
        host.Configuration.CovePaths.Add(new CovePath { Path = folder + "/scenes" });
        host.Whisparr.Mount(folder, folder);
        MoveTheRootFolder(host, folder + "/Scenes");

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, folder + "/Scenes/Scene.2026.mp4", Now));

        Assert.Equal([folder + "/scenes/Scene.2026.mp4"], await PathsAsync(host));
        Assert.Empty(await host.RefusedAsync());
    }

    // Whisparr names an upgrade from its naming format, which need not name the quality. It deletes only
    // its own name for the earlier file.
    [Fact]
    public async Task AnUpgradeWithTheNameOfTheEarlierFileIsPutBesideItOnTheSameScene()
    {
        await using var host = await StartAsync();
        var folder = host.LibraryFolder;
        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + InTheTree, Now, "the first file"));
        File.Delete(folder + InTheTree);

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + InTheTree, Now, "a larger upgrade of it"));

        var files = await host.FilesAsync();
        Assert.Equal(3, files.Count);
        Assert.Single(files.Where(file => file.VideoId is not null).Select(file => file.VideoId).Distinct());
        Assert.Equal("the first file", await File.ReadAllTextAsync(folder + "/Scene.2026.mp4", Ct));
        var upgrade = Assert.Single(files, file => file.Path.StartsWith(folder + "/Scene.2026 (", StringComparison.Ordinal));
        Assert.True(WhisparrSyncHost.IsOneFile(folder + InTheTree, upgrade.Path));
    }

    public enum Since
    {
        Nothing,
        RenamedByTheReader,
        CopiedToAnotherDrive,
        HalfwayThroughAMove,
    }

    // The webhook can send one import twice, and the history pass reads it once more. A move to another
    // drive makes a new file of the same size. Renamer deletes the old name before the library has the
    // new one. Cove's clock can be behind Whisparr's.
    [Theory]
    [InlineData(Since.Nothing, 0)]
    [InlineData(Since.RenamedByTheReader, 0)]
    [InlineData(Since.CopiedToAnotherDrive, 0)]
    [InlineData(Since.CopiedToAnotherDrive, 2)]
    [InlineData(Since.HalfwayThroughAMove, 0)]
    public async Task ADownloadTheLibraryAlreadyHasIsNotImportedAgainByEitherChannel(Since since, int minutesAhead)
    {
        await using var host = await StartAsync();
        var folder = host.LibraryFolder;
        var delivery = host.Whisparr.Downloads(Scene, Root + InTheTree, Now.AddMinutes(minutesAhead));
        await host.DeliverTakenAsync(delivery);
        await ChangeAsync(host, since);
        var files = await host.FilesAsync();

        await host.DeliverTakenAsync(delivery);
        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(files, await host.FilesAsync());
        Assert.Single(host.Scans.Imported);
        Assert.Empty(await host.RefusedAsync());
        Assert.Equal(
            since is Since.Nothing ? 1 : 0, Directory.GetFiles(folder, "Scene.2026*").Length);
        Assert.Single(host.Metadata.Merged);
    }

    // The history pass reads the record while the webhook's delivery of the same file still runs, and the
    // file is moved before that delivery ends.
    [Fact]
    public async Task ADownloadBothChannelsBringAtOnceIsImportedOnce()
    {
        await using var host = await StartAsync();
        var delivery = host.Whisparr.Downloads(Scene, Root + InTheTree, Now);
        Task? other = null;
        using var both = new ManualResetEventSlim();
        host.Scans.Refusing = _ =>
        {
            if (other is null)
            {
                // Long enough for the pass to reach the importer too, where nothing holds it back.
                other = Task.Run(() => RunningWorker.RunOnePassAsync(host), Ct);
                both.Wait(TimeSpan.FromSeconds(1), Ct);
            }
            else
            {
                both.Set();
            }

            return null;
        };
        var merging = host.Metadata.Merging;
        host.Metadata.Merging = async video =>
        {
            await ChangeAsync(host, Since.CopiedToAnotherDrive);
            return await merging(video);
        };

        await host.DeliverTakenAsync(delivery);
        await other!;

        Assert.Single(host.Scans.Imported);
    }

    // The same release downloaded again replaces a damaged file and has its size. An upgrade can follow
    // the first file at once and has another size.
    [Theory]
    [InlineData(1, "a file of one size")]
    [InlineData(0, "a file of another size than that")]
    public async Task ANewDownloadForASceneThatHasAFileIsImportedBesideIt(int daysLater, string content)
    {
        await using var host = await StartAsync();
        var folder = host.LibraryFolder;
        var scene = await host.Library.SceneAsync(Scene);
        Directory.CreateDirectory(folder + "/archive");
        await File.WriteAllTextAsync(folder + "/archive/earlier.mp4", "a file of one size", Ct);
        await host.Library.FileAsync(folder + "/archive/earlier.mp4", scene, "a file of one size".Length);

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + InTheTree, Now.AddDays(daysLater), content));

        Assert.Contains(new LibraryFile(folder + "/archive/Scene.2026.mp4", scene), await host.FilesAsync());
    }

    // Outside the tree the name Whisparr reports is the library's own, so a rename leaves nothing there.
    // The scene's file is the reported one where it has its size. The webhook and the history each give
    // that size in their own way.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task ARenamedDownloadIsListedAsMissingOnlyWhereItsSceneHasNoFileOfThatSize(
        bool sameSize, bool byTheWebhook)
    {
        await using var host = await StartAsync();
        var held = await host.AddFileAsync(host.LibraryFolder + "/owned/A Title.mp4", await host.Library.SceneAsync(Scene));
        var size = new FileInfo(held).Length + (sameSize ? 0 : 1);
        var delivery = host.Whisparr.Reports(Scene, Root + "/owned/Scene.2026.mp4", size, Now);

        if (byTheWebhook)
        {
            await host.DeliverTakenAsync(delivery);
        }
        else
        {
            await RunningWorker.RunOnePassAsync(host);
        }

        Assert.Empty(host.Scans.Imported);
        Assert.Equal(
            sameSize ? [] : [ImportRefusalCause.NotFoundUnderAnyRoot],
            (await host.RefusedAsync()).Select(refused => refused.Cause));
    }

    // Nothing was read in the root folder for it, so the folder can still be one Cove does not reach.
    [Fact]
    public async Task ARenamedDownloadLeavesTheOtherFilesOfItsRootFolderListed()
    {
        await using var host = await StartAsync();
        var held = await host.AddFileAsync(host.LibraryFolder + "/owned/A Title.mp4", await host.Library.SceneAsync(Scene));
        await host.DeliverTakenAsync(
            host.Whisparr.Reports(ExampleLibrary.OwnedScene, Root + "/missing.mp4", 20, Now));

        await host.DeliverTakenAsync(
            host.Whisparr.Reports(Scene, Root + "/owned/Scene.2026.mp4", new FileInfo(held).Length, Now));

        Assert.Equal(
            [(Root, Root + "/missing.mp4", ImportRefusalCause.NotFoundUnderAnyRoot)], await host.RefusedAsync());
    }

    // Whisparr reports each link it takes in like any import. Taken as one, the link would become a
    // second file of the scene with a number for a name. The user can have moved the root folder
    // since, or taken the identifier off the scene.
    [Theory]
    [InlineData(Root)]
    [InlineData(Root + "/held")]
    public async Task ALinkMadeForWhisparrIsNeitherImportedNorListedWhenItIsReportedBack(string rootFolder)
    {
        await using var host = await StartAsync();
        var folder = host.LibraryFolder;
        var studio = await host.Library.StudioAsync(ExampleLibrary.Studio);
        await host.AddFileAsync(
            folder + "/held/A Title.mp4", await host.Library.SceneAsync(ExampleLibrary.OwnedScene, studio));
        host.Whisparr.Holds(
            host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio));
        await host.LinkEntityAsync();
        var link = Assert.Single(WhisparrSyncHost.LinksIn(folder));
        await using (var db = host.NewContext())
        {
            db.RemoveRange(db.Set<VideoRemoteId>());
            await db.SaveChangesAsync(Ct);
        }

        MoveTheRootFolder(host, rootFolder);
        var files = await host.FilesAsync();

        await host.DeliverTakenAsync(host.Whisparr.Reports(
            ExampleLibrary.OwnedScene, Root + link[folder.Length..], new FileInfo(link).Length, Now));

        Assert.Equal(files, await host.FilesAsync());
        Assert.Empty(Directory.GetFiles(folder));
        Assert.Empty(await host.RefusedAsync());
    }

    // The folder is read out of the reported path, so a line for it would let a caller add one for each
    // folder it makes up.
    [Theory]
    [InlineData(Root + "/.wsync/a/Missing.mp4", ImportRefusalCause.NotFoundUnderAnyRoot)]
    [InlineData("/elsewhere/.wsync/a/Scene.2026.mp4", ImportRefusalCause.OutsideWhisparrRootFolders)]
    [InlineData(Root + "/.wsync/../Scene.2026.mp4", ImportRefusalCause.OutsideWhisparrRootFolders)]
    public async Task ARefusedFileInATreeOutsideEveryRootFolderIsListedUnderNoFolder(
        string reported, ImportRefusalCause cause)
    {
        await using var host = await StartAsync(Root + "/per-studio");
        await File.WriteAllTextAsync(host.LibraryFolder + "/Scene.2026.mp4", "a file of the reader", Ct);

        await host.DeliverTakenAsync(host.Whisparr.Reports(Scene, reported, 20, Now));

        Assert.Empty(host.Scans.Imported);
        Assert.Equal([("", reported, cause)], await host.RefusedAsync());
    }

    private static DateTimeOffset Now => DateTimeOffset.UtcNow;

    // What was read about the earlier one is held for a time.
    private static void MoveTheRootFolder(WhisparrSyncHost host, string rootFolder)
    {
        host.Whisparr.RootFolders.Clear();
        host.Whisparr.HoldsRootFolder(rootFolder, accessible: true);
        host.Clock.Advance(FolderAgreementCache.Lifetime);
    }

    private static async Task<WhisparrSyncHost> StartAsync(string rootFolder = Root)
    {
        var host = await WhisparrSyncHost.StartAsync(clock: new MovableClock(DateTimeOffset.UtcNow));
        if (rootFolder != Root)
        {
            host.Whisparr.RootFolders.Clear();
            host.Whisparr.HoldsRootFolder(rootFolder, accessible: true);
        }

        await host.FinishSetupAsync();
        await host.StoreOptionsAsync((await host.StoredOptionsAsync()) with
        {
            Connection = (await host.StoredOptionsAsync()).Connection! with
            {
                BackstopWatermarkUtc = DateTimeOffset.UtcNow.AddDays(-1),
            },
        });
        return host;
    }

    private static async Task ChangeAsync(WhisparrSyncHost host, Since since)
    {
        var folder = host.LibraryFolder;
        var row = await host.Library.FileAtAsync(folder + "/Scene.2026.mp4");
        switch (since)
        {
            case Since.RenamedByTheReader:
                File.Move(folder + "/Scene.2026.mp4", folder + "/A Title.mp4");
                await host.Library.ChangeAsync<VideoFile>(row!.Value, file => file.Basename = "A Title.mp4");
                break;
            case Since.CopiedToAnotherDrive:
                Directory.CreateDirectory(folder + "/archive");
                File.Copy(folder + "/Scene.2026.mp4", folder + "/archive/A Title.mp4");
                File.Delete(folder + "/Scene.2026.mp4");
                await host.Library.ChangeAsync<VideoFile>(row!.Value, file =>
                {
                    file.Basename = "A Title.mp4";
                    file.ParentFolder = new Folder { Path = folder + "/archive" };
                });
                break;
            case Since.HalfwayThroughAMove:
                File.Delete(folder + "/Scene.2026.mp4");
                break;
        }
    }

    // Without the file every finished setup starts with.
    private static async Task<IEnumerable<string>> PathsAsync(WhisparrSyncHost host)
        => (await host.FilesAsync()).Where(file => file.VideoId is not null).Select(file => file.Path);
}
