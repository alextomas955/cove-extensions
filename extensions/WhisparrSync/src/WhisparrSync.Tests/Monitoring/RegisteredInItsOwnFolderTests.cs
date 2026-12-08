using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Linking;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// The library the instance refuses today: two entities whose files sit in one folder. The instance
// holds one entity per folder, so without a folder of its own the second entity registers nowhere.
//
// Both roots are spelled the same in Cove and on the instance, so what the entity is registered at
// is the tree's own doing rather than the addressing chain's.
public sealed class RegisteredInItsOwnFolderTests
{
    private const string AcceptedFixture = "whisparr-v5-5.0.0.320-scene-add-accepted.json";

    private const string CoveRoot = "/config/library";

    private const string SharedFolder = CoveRoot + "/every scene";

    private const string FirstScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    private const string SecondScene = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private const string LinksIntoPlace = """{"copyUsingHardlinks":true}""";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EachSceneSharingOneLibraryFolderRegistersAtAFolderOfItsOwn()
    {
        await using var host = await SceneHostAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await SeedSceneAsync(host, studioId, FirstScene);
        await SeedSceneAsync(host, studioId, SecondScene);

        await RunAsync(host);

        Assert.Equal(
            [FolderOf(FirstScene), FolderOf(SecondScene)],
            Adds(host).Select(call => call.Defaults!.EntityFolderPath).Order(StringComparer.Ordinal));
    }

    // A link adds a name and not a file: one link per library file, each pointing at the file the
    // library already held.
    [Fact]
    public async Task EachScenesOwnFileIsReachableInThatFolderUnderASecondName()
    {
        await using var host = await SceneHostAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        var first = await SeedSceneAsync(host, studioId, FirstScene);
        var second = await SeedSceneAsync(host, studioId, SecondScene);

        await RunAsync(host);

        Assert.Equal(
            [first, second],
            host.TreeLinks.Links.Values.Order(StringComparer.Ordinal));
        Assert.Single(host.TreeLinks.NamesIn(FolderOf(FirstScene)));
        Assert.Single(host.TreeLinks.NamesIn(FolderOf(SecondScene)));
    }

    [Fact]
    public async Task TheHostsOwnScanIsKeptOutOfTheWholeTree()
    {
        await using var host = await SceneHostAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await SeedSceneAsync(host, studioId, FirstScene);
        await SeedSceneAsync(host, studioId, SecondScene);

        await RunAsync(host);

        Assert.Equal(
            "*",
            Assert.Contains(
                TreePathGuard.TreeRootUnder(CoveRoot)!,
                host.TreeLinks.IgnoreFiles));
    }

    // A second run over an unchanged library writes nothing: the name each link carries is the
    // identity of the file it points at, so the first run's names are the ones this one composes.
    [Fact]
    public async Task ASecondRunOverTheSameLibraryAddsNoSecondName()
    {
        await using var host = await SceneHostAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await SeedSceneAsync(host, studioId, FirstScene);

        await RunAsync(host);
        var afterOne = host.TreeLinks.Links.Keys.Order(StringComparer.Ordinal).ToList();
        await RunAsync(host);

        Assert.Single(afterOne);
        Assert.Equal(afterOne, host.TreeLinks.Links.Keys.Order(StringComparer.Ordinal));
    }

    // The entry goes out against the entity the run registered, addressed inside that entity's own
    // folder, so the instance is never asked to parse a scene out of a file name.
    [Fact]
    public async Task TheScenesFileIsAttachedFromItsOwnFolderInTheSameRun()
    {
        await using var host = await SceneHostAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await SeedSceneAsync(host, studioId, FirstScene);

        await RunAsync(host);

        var read = Assert.Single(
            host.Client.Acting,
            call => call.Verb == nameof(IWhisparrClient.ReadFileAsync));
        Assert.StartsWith(FolderOf(FirstScene) + "/", read.Folder!, StringComparison.Ordinal);
        Assert.Contains(
            host.Client.Acting,
            call => call.Verb == nameof(RecordingWhisparrClient.AttachOwnedFilesAsync));
    }

    // The state the walk cannot reach on its own. A reader deleting an entity's last file leaves
    // that entity owning nothing, so the library offers it to no run and no folder is built for it,
    // while its link goes on holding every byte of the file that was deleted.
    [Fact]
    public async Task ALinkLeftByAnEntityTheLibraryNoLongerHoldsAFileForIsTakenBack()
    {
        await using var host = await SceneHostAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await SeedSceneAsync(host, studioId, FirstScene);
        var stranded = Stranded(host, SecondScene, SharedFolder + "/the deleted scene.mp4");

        await RunAsync(host);

        Assert.Empty(host.TreeLinks.NamesIn(FolderOf(SecondScene)));
        Assert.DoesNotContain(stranded, host.TreeLinks.Links.Keys);
        Assert.Single(host.TreeLinks.NamesIn(FolderOf(FirstScene)));
    }

    // The link a run of this extension's left behind for an entity, and the library file it was
    // made from taken away underneath it, which is what the deletion leaves on disk.
    private static string Stranded(MonitorHost host, string remoteId, string libraryFile)
    {
        var links = host.TreeLinks;
        var name = TreePathGuard.LinkPathIn(
            FolderOf(remoteId), links.Identify(libraryFile)!.Identity, libraryFile)!;
        Assert.Equal(LinkOutcome.Linked, links.Link(libraryFile, name));
        links.Forget(libraryFile);

        return PathCandidateGuard.Normalize(name);
    }

    // The figure the phase is judged on, read off the line a reader is actually left with. It is
    // asserted against what the tree holds rather than against a number this test also composed.
    [Fact]
    public async Task TheSceneRunSaysHowManyGotAFolderAndHowManyFilesWereLinked()
    {
        await using var host = await SceneHostAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await SeedSceneAsync(host, studioId, FirstScene);
        await SeedSceneAsync(host, studioId, SecondScene);

        var ending = await RunAsync(host);

        Assert.Contains(
            string.Create(
                CultureInfo.InvariantCulture,
                $"{FoldersInTree(host):N0} given a folder of their own, "
                    + $"{host.TreeLinks.Links.Count:N0} linked"),
            ending,
            StringComparison.Ordinal);
    }

    // Read off the tree rather than counted from the seeding, so a run that built fewer folders
    // than it registered entities is visible.
    private static int FoldersInTree(MonitorHost host)
        => host.TreeLinks.Links.Keys
            .Select(name => name[..name.LastIndexOf('/')])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

    private static string FolderOf(string remoteId)
        => FolderIn(remoteId);

    private static string FolderIn(string remoteId)
        => TreePathGuard.EntityFolderIn(
            TreePathGuard.TreeRootUnder(CoveRoot)!, remoteId)!;

    private static IEnumerable<ActingCall> Adds(MonitorHost host)
        => host.Client.Acting
            .Where(call => call.Verb == nameof(IWhisparrClient.AddSceneAsync));

    // Its own file, in the folder every other scene's file sits in.
    private static async Task<string> SeedSceneAsync(
        MonitorHost host, int studioId, string remoteId)
    {
        var videoId = await host.SeedStudioSceneAsync(
            studioId, MonitorHost.StoredEndpoint, remoteId);
        return await host.SeedSceneFileAsync(videoId, SharedFolder);
    }

    private static Task<MonitorHost> SceneHostAsync()
        => HostAsync(host => host.Client
            .Answering(
                nameof(IWhisparrClient.AddSceneAsync),
                RecordingWhisparrClient.Json(201, ProbeFixtures.Read(AcceptedFixture))));

    private static async Task<MonitorHost> HostAsync(Action<MonitorHost> answering)
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = CoveRoot }] });

        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadHardlinkSettingAsync),
                RecordingWhisparrClient.Json(200, LinksIntoPlace))
            .Answering(
                nameof(IWhisparrClient.ReadNamingSettingsAsync),
                RecordingWhisparrClient.Json(200, RecordingWhisparrClient.LeavesNamesAlone))
            .Answering(
                nameof(RecordingWhisparrClient.AttachOwnedFilesAsync), RecordingWhisparrClient.Json(200, "{}"));

        answering(host);
        return host;
    }

    // The ending the host shows, which is the last summary the run set.
    private static async Task<string> RunAsync(MonitorHost host)
    {
        await host.ShareTheLibraryMountAsync();

        using var content = new StringContent(
            """{"alsoMonitor":false}""", Encoding.UTF8, "application/json");

        var answered = await host.Http.PostAsync(
            "/api/extensions/" + host.ExtensionId + "/sync/run", content, TestCt);
        answered.EnsureSuccessStatusCode();
        Assert.NotNull(await answered.Content.ReadFromJsonAsync<SyncEnqueued>(TestCt));

        var progress = new RecordingJobProgress();
        await host.RunEnqueuedBatchAsync(progress);

        return progress.Summaries[^1];
    }
}
