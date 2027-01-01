using Cove.Core.Entities;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

public sealed class ImportRefusalTests
{
    private const string Root = WhisparrDouble.RootFolder;

    private const string Scene = ExampleLibrary.OtherScene;

    private const string Reported = Root + "/arrived/scene.mp4";

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task AFileThatIsNotThereIsListedUnderItsRootFolderOnce()
    {
        await using var host = await StartAsync();
        var delivery = host.Whisparr.Reports(Scene, Reported, 20, Now);

        await host.DeliverTakenAsync(delivery);
        await host.DeliverTakenAsync(delivery);

        var line = Assert.Single((await BannerAsync(host)).Roots);
        Assert.Equal((Root, 1), (line.Root, line.CountSinceLastSuccess));
        Assert.Equal(
            new ImportBannerPathLine(Reported, ImportRefusalCause.NotFoundUnderAnyRoot, CanRetry: true, HasSceneId: true),
            Assert.Single(line.NewestPaths));
        Assert.Empty(host.Scans.Imported);
    }

    // Cove keeps a shortened path or identifier past its limit. Run again from one, the import would look
    // for another file or another scene.
    [Theory]
    [InlineData(512, 0)]
    [InlineData(0, 129)]
    public async Task AFileWhoseReportIsTooLongToKeepCannotBeRunAgain(int longerPath, int longerIdentifier)
    {
        await using var host = await StartAsync();

        await host.DeliverTakenAsync(host.Whisparr.Reports(
            Scene + new string('1', longerIdentifier), Root + "/" + new string('a', longerPath) + ".mp4", 20, Now));

        Assert.False(Assert.Single(Assert.Single((await BannerAsync(host)).Roots).NewestPaths).CanRetry);
    }

    // Whisparr sends a delivery for each file, and Cove hands the whole stored value to its settings
    // page, so one that says nothing new is not saved.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADeliveryThatSaysNothingNewSavesNothing(bool arrived)
    {
        await using var host = await StartAsync();
        await host.DeliverTakenAsync(host.Whisparr.Reports(ExampleLibrary.OwnedScene, "/elsewhere/other.mp4", 20, Now));
        var delivery = arrived
            ? host.Whisparr.Downloads(Scene, Reported, Now)
            : host.Whisparr.Reports(Scene, Reported, 20, Now);
        await host.DeliverTakenAsync(delivery);
        var writes = host.Store.SetCallCount;

        await host.DeliverTakenAsync(delivery);

        Assert.Equal(writes, host.Store.SetCallCount);
    }

    // Two library folders hold the file at the same place and size, and no file Cove has scanned says
    // which of them Whisparr's root folder is.
    [Fact]
    public async Task AFileFoundInTwoLibraryFoldersIsListedAndNoneOfThemIsTaken()
    {
        await using var host = await StartAsync();
        var first = host.LibraryFolder;
        await host.Library.ForgetFileAsync(first + "/held/scene.mp4");
        await host.RestartAsync();
        host.Whisparr.Downloads(Scene, Reported, Now);
        var second = host.AddLibraryFolder("/another");
        Directory.CreateDirectory(second + "/arrived");
        File.Copy(first + "/arrived/scene.mp4", second + "/arrived/scene.mp4");

        await RunningWorker.RunOnePassAsync(host);

        Assert.Empty(host.Scans.Imported);
        Assert.Equal([(Root, Reported, ImportRefusalCause.AmbiguousCandidates)], await host.RefusedAsync());
    }

    // The drive with the folder was away, or its library path was wrong. That the next file arrives says
    // nothing about the files before it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFileThatArrivesLeavesTheOtherFilesOfItsRootFolderListed(bool foundByAScan)
    {
        await using var host = await StartAsync();
        await host.DeliverTakenAsync(host.Whisparr.Reports(ExampleLibrary.OwnedScene, Root + "/missing.mp4", 20, Now));
        var delivery = host.Whisparr.Downloads(Scene, Reported, Now);
        if (foundByAScan)
        {
            await host.Library.FileAsync(
                host.LibraryFolder + "/arrived/scene.mp4", await host.Library.SceneAsync());
        }

        await host.DeliverTakenAsync(delivery);

        Assert.Equal(
            [(Root, Root + "/missing.mp4", ImportRefusalCause.NotFoundUnderAnyRoot)], await host.RefusedAsync());
    }

    // Whisparr deleted that file, so it can never arrive. Its path is stored shortened where it is long.
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 0)]
    [InlineData(false, 600)]
    public async Task AFileThatWhisparrReplacedLeavesTheListAlsoWhereTheBetterOneDoesNotArrive(
        bool arrives, int longerPath)
    {
        await using var host = await StartAsync();
        var replaced = Root + "/" + new string('a', longerPath) + "720p.mp4";
        await host.DeliverTakenAsync(host.Whisparr.Reports(Scene, replaced, 20, Now.AddHours(-1)));
        Assert.Single(await host.RefusedAsync());

        host.Whisparr.Deletes(Scene, replaced, Now);
        await host.DeliverTakenAsync(arrives
            ? host.Whisparr.Downloads(Scene, Reported, Now)
            : host.Whisparr.Reports(Scene, Reported, 20, Now));
        await RunningWorker.RunOnePassAsync(host);

        Assert.Equal(arrives ? [] : [Reported], (await host.RefusedAsync()).Select(listed => listed.Path));
    }

    public enum Fault
    {
        NoRootFolderInWhisparr,
        RootFoldersNotRead,
        OutsideEveryRootFolder,
        NoLibraryFolderInCove,
    }

    // None of these is the fault of one of Whisparr's root folders, so the line names none.
    [Theory]
    [InlineData(Fault.NoRootFolderInWhisparr, ImportRefusalCause.NoWhisparrRootFolders)]
    [InlineData(Fault.RootFoldersNotRead, ImportRefusalCause.WhisparrRootFoldersNotRead)]
    [InlineData(Fault.OutsideEveryRootFolder, ImportRefusalCause.OutsideWhisparrRootFolders)]
    [InlineData(Fault.NoLibraryFolderInCove, ImportRefusalCause.NoLibraryFolders)]
    public async Task AFaultInTheSetupIsListedUnderNoRootFolder(Fault fault, ImportRefusalCause cause)
    {
        await using var host = await StartAsync();
        var reported = fault is Fault.OutsideEveryRootFolder ? "/elsewhere/scene.mp4" : Reported;
        var delivery = fault is Fault.OutsideEveryRootFolder
            ? host.Whisparr.Reports(Scene, reported, 20, Now)
            : host.Whisparr.Downloads(Scene, reported, Now);
        if (fault is Fault.NoRootFolderInWhisparr)
        {
            host.Whisparr.RootFolders.Clear();
        }

        if (fault is Fault.RootFoldersNotRead)
        {
            host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "rootfolder");
        }

        if (fault is Fault.NoLibraryFolderInCove)
        {
            host.Configuration.CovePaths.Clear();
        }

        await host.DeliverTakenAsync(delivery);

        Assert.Empty(host.Scans.Imported);
        Assert.Equal([("", reported, cause)], await host.RefusedAsync());
    }

    // The files came from one root folder, and a file that arrives later says nothing about the one Cove
    // could not take then.
    [Fact]
    public async Task AFileRefusedForTheSetupStaysListedUntilThatFileIsImported()
    {
        await using var host = await StartAsync();
        var paths = host.Configuration.CovePaths.ToList();
        host.Configuration.CovePaths.Clear();
        var earlier = host.Whisparr.Downloads(ExampleLibrary.OwnedScene, Root + "/earlier.mp4", Now);
        await host.DeliverTakenAsync(earlier);
        host.Configuration.CovePaths.AddRange(paths);

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Reported, Now));
        Assert.Equal([("", Root + "/earlier.mp4", ImportRefusalCause.NoLibraryFolders)], await host.RefusedAsync());

        await host.DeliverTakenAsync(earlier);
        Assert.Empty(await host.RefusedAsync());
        Assert.Equal(2, host.Scans.Imported.Count);
    }

    // The two that Cove's importer raises. The path is the user's, and the log names it nowhere.
    [Theory]
    [InlineData(typeof(FileNotFoundException))]
    [InlineData(typeof(InvalidOperationException))]
    public async Task AFileCovesImporterRefusesIsListedUnderItsRootFolder(Type raised)
    {
        await using var host = await StartAsync();
        host.Scans.Refusing = path => raised == typeof(FileNotFoundException)
            ? new FileNotFoundException(message: null, fileName: path)
            : new InvalidOperationException();

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Reported, Now));

        Assert.Equal([(Root, Reported, ImportRefusalCause.Unreadable)], await host.RefusedAsync());
        await using (var db = host.NewContext())
        {
            Assert.Empty(db.Set<Video>());
        }

        Assert.Single(host.Log.Lines, line => line.Message.Contains(raised.Name, StringComparison.Ordinal));
        Assert.DoesNotContain(host.Log.Lines, line => line.Message.Contains("arrived/scene.mp4", StringComparison.Ordinal));
    }

    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await WhisparrSyncHost.StartSetUpAsync(new MovableClock(Now));

        // The setup has read the root folders, and they are kept for a while.
        host.Clock.Advance(ReportedRootCache.Lifetime);
        return host;
    }

    private static Task<ImportBannerView> BannerAsync(WhisparrSyncHost host)
        => host.GetAsync<ImportBannerView>("import/banner");
}
