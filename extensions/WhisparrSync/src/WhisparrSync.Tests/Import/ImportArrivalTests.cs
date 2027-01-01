using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Deleting;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// The library folder is a real one.
public sealed class ImportArrivalTests
{
    private const string Root = WhisparrDouble.RootFolder;

    private const string Scene = ExampleLibrary.OtherScene;

    private const string Arrived = "/a-studio/Scene.2026.mp4";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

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

    // Whisparr names an upgrade from its naming format, which need not name the quality. It deletes the
    // earlier file first. The scan reads the new one.
    [Fact]
    public async Task AnUpgradeWithTheNameOfTheEarlierFileTakesItsPlaceAndIsScanned()
    {
        await using var host = await StartAsync();
        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + Arrived, Now, "the first file"));
        var first = await host.FilesAsync();

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + Arrived, Now, "a larger upgrade of it"));
        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(first, await host.FilesAsync());
        Assert.Equal([host.LibraryFolder + Arrived], Assert.Single(host.Scans.Started)!.Paths);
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
        var delivery = host.Whisparr.Downloads(Scene, Root + Arrived, Now.AddMinutes(minutesAhead));
        await host.DeliverTakenAsync(delivery);
        await ChangeAsync(host, since);
        var files = await host.FilesAsync();

        await host.DeliverTakenAsync(delivery);
        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(files, await host.FilesAsync());
        Assert.Single(host.Scans.Imported);
        Assert.Empty(await host.RefusedAsync());
        Assert.Equal(
            since is Since.Nothing ? 1 : 0, Directory.GetFiles(folder + "/a-studio", "Scene.2026*").Length);
        Assert.Single(host.Metadata.Merged);
    }

    // The history pass reads the record while the webhook's delivery of the same file still runs, and the
    // file is moved before that delivery ends.
    [Fact]
    public async Task ADownloadBothChannelsBringAtOnceIsImportedOnce()
    {
        await using var host = await StartAsync();
        var delivery = host.Whisparr.Downloads(Scene, Root + Arrived, Now);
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

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + Arrived, Now.AddDays(daysLater), content));

        Assert.Contains(new LibraryFile(folder + Arrived, scene), await host.FilesAsync());
    }

    // The name Whisparr reports is the library's own, so a rename leaves nothing there.
    // The scene's file is the reported one where it has its size. The webhook and the history each give
    // that size in their own way. The scene can be in Cove twice.
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, false, true)]
    public async Task ARenamedDownloadIsListedAsMissingOnlyWhereItsSceneHasNoFileOfThatSize(
        bool sameSize, bool byTheWebhook, bool isThereTwice)
    {
        await using var host = await StartAsync();
        if (isThereTwice)
        {
            await host.Library.SceneAsync(Scene);
        }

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

    // Whisparr reports each file it is given like any import, and names no download with it. The user can
    // have taken the identifier off the scene since.
    [Fact]
    public async Task AFileOfTheLibraryThatWhisparrReportsBackChangesNothing()
    {
        await using var host = await StartAsync();
        var file = await host.AddFileAsync(
            host.LibraryFolder + "/held/A Title.mp4", await host.Library.SceneAsync(ExampleLibrary.OwnedScene));
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene));
        await host.SyncLibraryAsync();
        await using (var db = host.NewContext())
        {
            db.RemoveRange(db.Set<VideoRemoteId>());
            await db.SaveChangesAsync(Ct);
        }

        var files = await host.FilesAsync();
        var delivery = host.Whisparr.Reports(
            ExampleLibrary.OwnedScene, Root + "/held/A Title.mp4", new FileInfo(file).Length, Now);

        await host.DeliverTakenAsync(delivery);

        Assert.Equal(files, await host.FilesAsync());
        Assert.Empty(host.Scans.Imported);
        Assert.Empty(host.Metadata.Merged);
        Assert.Empty(await host.RefusedAsync());
        await using var after = host.NewContext();
        Assert.Empty(after.Set<VideoRemoteId>());
    }

    // Whisparr can have the files of both videos, and only one is noted as the one that it was given.
    [Theory]
    [InlineData("/held/one.mp4")]
    [InlineData("/held/two.mp4")]
    public async Task AFileOfEitherOfTwoVideosThatAreOneSceneIsReportedBackWithoutEffect(string reported)
    {
        await using var host = await StartAsync();
        foreach (var name in (string[])["/held/one.mp4", "/held/two.mp4"])
        {
            await host.AddFileAsync(
                host.LibraryFolder + name, await host.Library.SceneAsync(ExampleLibrary.OwnedScene));
        }

        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene));
        await host.SyncLibraryAsync();
        var noted = await host.NotedFilesAsync();
        Assert.Single(noted);

        await host.DeliverTakenAsync(host.Whisparr.Reports(
            ExampleLibrary.OwnedScene,
            Root + reported,
            new FileInfo(host.LibraryFolder + reported).Length,
            Now));

        Assert.Equal(noted, await host.NotedFilesAsync());
        Assert.Empty(host.Scans.Imported);
        Assert.Empty(host.Metadata.Merged);
        Assert.Empty(await host.RefusedAsync());
    }

    // Cove learns of the second file only after Whisparr reported it, so the first try cannot tell whose it is.
    [Fact]
    public async Task ATryAgainForTheOtherVideoOfASceneLeavesTheNotedOne()
    {
        await using var host = await StartAsync();
        await host.AddFileAsync(
            host.LibraryFolder + "/held/one.mp4", await host.Library.SceneAsync(ExampleLibrary.OwnedScene));
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene));
        await host.SyncLibraryAsync();
        var noted = await host.NotedFilesAsync();
        var second = host.LibraryFolder + "/held/two.mp4";
        await File.WriteAllTextAsync(second, "a second copy", Ct);
        var copy = await host.Library.SceneAsync(ExampleLibrary.OwnedScene);
        await host.DeliverTakenAsync(host.Whisparr.Reports(
            ExampleLibrary.OwnedScene, Root + "/held/two.mp4", "a second copy".Length, Now));
        var listed = Assert.Single(await host.RefusedAsync());
        Assert.Equal(ImportRefusalCause.AmbiguousIdentity, listed.Cause);
        await host.Library.FileAsync(second, copy, "a second copy".Length);

        var tried = await host.PostAsync<ImportRetryResult>(
            "import/banner/retry", new ImportRetryRequest(listed.Root, listed.Path));

        Assert.Equal(ImportRetryOutcome.InLibrary, tried.Outcome);
        Assert.Empty(await host.RefusedAsync());
        Assert.Equal(noted, await host.NotedFilesAsync());
    }

    // Each pass reads the newest record again. A sync can have given Whisparr the other file since.
    [Fact]
    public async Task ALaterPassOverADownloadLeavesTheVideoThatASyncNotedSince()
    {
        await using var host = await StartAsync();
        var other = await host.Library.SceneAsync(Scene);
        var found = await host.Library.SceneAsync(Scene);
        host.Whisparr.Downloads(Scene, Root + Arrived, Now.AddMinutes(-1));
        await host.Library.FileAsync(host.LibraryFolder + Arrived, found);
        await RunningWorker.RunOnePassAsync(host);
        Assert.Equal(found, Assert.Single(await host.NotedFilesAsync()).VideoId);
        var file = await host.AddFileAsync(host.LibraryFolder + "/held/other.mp4", other);
        using (var scope = host.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<DownloadedScenePort>()
                .NoteGivenAsync(Scene, other, file, Ct);
        }

        var noted = await host.NotedFilesAsync();
        Assert.Equal(other, Assert.Single(noted).VideoId);

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(noted, await host.NotedFilesAsync());
        Assert.Empty(await host.RefusedAsync());
    }

    // The first pass cannot tell whose file it is. Cove's scan then makes a video for it.
    [Fact]
    public async Task AListedDownloadIsTakenByALaterPassOnceAVideoOfItsSceneHasIt()
    {
        await using var host = await StartAsync();
        await host.AddFileAsync(host.LibraryFolder + "/held/one.mp4", await host.Library.SceneAsync(Scene));
        host.Whisparr.Holds(host.Whisparr.Knows(Scene));
        await host.SyncLibraryAsync();
        var copy = await host.Library.SceneAsync(Scene);
        host.Whisparr.Downloads(Scene, Root + Arrived, Now.AddMinutes(-1));
        await RunningWorker.RunOnePassAsync(host);
        Assert.Equal(ImportRefusalCause.AmbiguousIdentity, Assert.Single(await host.RefusedAsync()).Cause);
        await host.Library.FileAsync(host.LibraryFolder + Arrived, copy);

        await RunningWorker.RunOnePassAsync(host);

        Assert.Empty(await host.RefusedAsync());
        Assert.Equal(copy, Assert.Single(await host.NotedFilesAsync()).VideoId);
    }

    // The history names a file by the name that it had before it was renamed. Only a video that the webhook
    // noted before says whose it is.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARenamedDownloadIsTakenForTheNotedOneOfTwoCopiesOfOneSize(bool isNoted)
    {
        const string content = "two copies of one size";
        await using var host = await StartAsync();
        var folder = host.LibraryFolder;
        var other = await host.Library.SceneAsync(Scene);
        Directory.CreateDirectory(folder + "/held");
        await File.WriteAllTextAsync(folder + "/held/other.mp4", content, Ct);
        await host.Library.FileAsync(folder + "/held/other.mp4", other, content.Length);
        var found = await host.Library.SceneAsync(Scene);
        var delivery = host.Whisparr.Downloads(Scene, Root + Arrived, Now.AddMinutes(-1), content);
        await host.Library.FileAsync(folder + Arrived, found, content.Length);
        if (isNoted)
        {
            await host.DeliverTakenAsync(delivery);
        }

        File.Move(folder + Arrived, folder + "/held/renamed.mp4");
        await host.Library.ForgetFileAsync(folder + Arrived);
        await host.Library.FileAsync(folder + "/held/renamed.mp4", found, content.Length);

        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(
            isNoted ? [] : [ImportRefusalCause.AmbiguousIdentity],
            (await host.RefusedAsync()).Select(refused => refused.Cause));
        Assert.Equal(isNoted ? [found] : [], (await host.NotedFilesAsync()).Select(file => file.VideoId).Distinct());
    }

    // The folder is read out of the reported path, so a line for it would let a caller add one for each
    // folder it makes up.
    [Theory]
    [InlineData("/elsewhere/a/Scene.2026.mp4")]
    [InlineData(Root + "/another/../Scene.2026.mp4")]
    public async Task AFileOutsideEveryRootFolderIsListedUnderNoFolder(string reported)
    {
        await using var host = await StartAsync(Root + "/per-studio");
        await File.WriteAllTextAsync(host.LibraryFolder + "/Scene.2026.mp4", "a file of the reader", Ct);

        await host.DeliverTakenAsync(host.Whisparr.Reports(Scene, reported, 20, Now));

        Assert.Empty(host.Scans.Imported);
        Assert.Equal([("", reported, ImportRefusalCause.OutsideWhisparrRootFolders)], await host.RefusedAsync());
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
        var row = await host.Library.FileAtAsync(folder + Arrived);
        switch (since)
        {
            case Since.RenamedByTheReader:
                File.Move(folder + Arrived, folder + "/a-studio/A Title.mp4");
                await host.Library.ChangeAsync<VideoFile>(row!.Value, file => file.Basename = "A Title.mp4");
                break;
            case Since.CopiedToAnotherDrive:
                Directory.CreateDirectory(folder + "/archive");
                File.Copy(folder + Arrived, folder + "/archive/A Title.mp4");
                File.Delete(folder + Arrived);
                await host.Library.ChangeAsync<VideoFile>(row!.Value, file =>
                {
                    file.Basename = "A Title.mp4";
                    file.ParentFolder = new Folder { Path = folder + "/archive" };
                });
                break;
            case Since.HalfwayThroughAMove:
                File.Delete(folder + Arrived);
                break;
        }
    }

    // Without the file every finished setup starts with.
    private static async Task<IEnumerable<string>> PathsAsync(WhisparrSyncHost host)
        => (await host.FilesAsync()).Where(file => file.VideoId is not null).Select(file => file.Path);
}
