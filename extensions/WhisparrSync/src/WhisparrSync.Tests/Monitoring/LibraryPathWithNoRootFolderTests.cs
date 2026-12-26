using Cove.Core.Interfaces;
using WhisparrSync.Linking;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// Whisparr imports a file it cannot hard link by copying it, and reports a successful import. A
// library path that shares no first folder with a root folder can be on another drive.
public sealed class LibraryPathWithNoRootFolderTests
{
    private const string Reached = "/data1";

    private const string Unreached = "/data2";

    private const string FirstScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    private const string SecondScene = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private const string NoRootFolder =
        "Whisparr has no root folder for /data2. Add one in Whisparr's Settings → Media Management.";

    [Fact]
    public async Task ASyncAddsAndImportsOnlyTheSceneARootFolderCanTakeAndNamesTheOtherLibraryPath()
    {
        await using var host = await HostAsync(rootFolder: Reached);
        await SeedSceneAsync(host, Unreached + "/clips", SecondScene);
        await SeedSceneAsync(host, Reached + "/scenes", FirstScene);

        var ending = await host.RunLibrarySyncAsync();

        Assert.Equal(FolderOn(Reached, FirstScene), Assert.Single(Adds(host)).Defaults!.EntityFolderPath);
        Assert.StartsWith(
            FolderOn(Reached, FirstScene) + "/", Assert.Single(ImportedPaths(host)), StringComparison.Ordinal);
        Assert.Equal(
            "1 scene added, 1 not added to Whisparr. 2 folders created, 2 files linked, "
                + "1 imported by Whisparr. " + NoRootFolder,
            ending);
    }

    [Fact]
    public async Task ASyncThatCanAddNoSceneFailsWithTheReason()
    {
        await using var host = await HostAsync(rootFolder: Reached);
        await SeedSceneAsync(host, Unreached + "/clips", SecondScene);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(host.RunLibrarySyncAsync);

        Assert.Empty(Adds(host));
        Assert.Empty(ImportedPaths(host));
        Assert.Equal(
            "Nothing was added. 1 scene not added to Whisparr. 1 folder created, 1 file linked, "
                + "0 imported by Whisparr. " + NoRootFolder,
            failure.Message);
    }

    [Fact]
    public async Task ASceneWhisparrHoldsWithNoFileGetsNoImportFromSuchALibraryPath()
    {
        await using var host = await HostAsync(rootFolder: Reached);
        host.Client.HeldSceneCards[SecondScene] =
            new WhisparrHeldCard(true, false, 31, Reached + "/scenes/held");
        await SeedSceneAsync(host, Unreached + "/clips", SecondScene);

        var ending = await host.RunLibrarySyncAsync();

        Assert.Empty(ImportedPaths(host));
        Assert.Equal(
            "Nothing was added. 1 scene already in Whisparr. 1 folder created, 1 file linked, "
                + "0 imported by Whisparr. " + NoRootFolder,
            ending);
    }

    [Fact]
    public async Task ASyncWhoseLookupsGetNoAnswerInSuchALibraryPathStops()
    {
        await using var host = await HostAsync(rootFolder: Reached);
        host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadHeldSceneCardsAsync));
        for (var scene = 1; scene <= 5; scene++)
        {
            await SeedSceneAsync(
                host, $"{Unreached}/clips {scene}", $"{scene:x8}-0000-4000-8000-000000000000");
        }

        await Assert.ThrowsAsync<WhisparrStoppedAnsweringException>(host.RunLibrarySyncAsync);

        Assert.Equal(
            3, host.Client.Verbs.Count(verb => verb == nameof(IWhisparrClient.ReadHeldSceneCardsAsync)));
    }

    // Neither folder is inside the other, and one drive is mounted at the folder that holds both.
    [Fact]
    public async Task AFileBesideTheRootFolderInOneFirstFolderIsStillImportedFromItsLink()
    {
        await using var host = await HostAsync(rootFolder: "/data/whisparr", "/data/library");
        await SeedSceneAsync(host, "/data/library/scenes", FirstScene);

        await host.RunLibrarySyncAsync();

        Assert.Equal("/data/whisparr", Assert.Single(Adds(host)).Defaults!.RootFolderPath);
        Assert.StartsWith(
            FolderOn("/data/library", FirstScene) + "/",
            Assert.Single(ImportedPaths(host)),
            StringComparison.Ordinal);
    }

    private static string FolderOn(string libraryPath, string scene)
        => TreePathGuard.EntityFolderIn(TreePathGuard.TreeRootUnder(libraryPath)!, scene)!;

    private static IEnumerable<ActingCall> Adds(MonitorHost host)
        => host.Client.Acting.Where(call => call.Verb == nameof(IWhisparrClient.AddSceneAsync));

    private static IEnumerable<string> ImportedPaths(MonitorHost host)
        => host.Client.Acting
            .Where(call => call.Verb == nameof(RecordingWhisparrClient.AttachOwnedFilesAsync))
            .SelectMany(call => call.Body!.AsArray())
            .Select(file => file!["path"]!.GetValue<string>());

    private static async Task SeedSceneAsync(MonitorHost host, string folder, string scene)
    {
        var studioId = await host.SeedStudioAsync(null, null);
        var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, scene);
        await host.SeedSceneFileAsync(videoId, folder);
    }

    private static async Task<MonitorHost> HostAsync(string rootFolder, params string[] libraryPaths)
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration
            {
                CovePaths =
                [
                    .. (libraryPaths.Length > 0 ? libraryPaths : [Reached, Unreached])
                        .Select(path => new CovePath { Path = path }),
                ],
            });
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadRootFoldersAsync),
                RecordingWhisparrClient.Json(
                    200, $$"""[{"id":1,"path":"{{rootFolder}}","accessible":true}]"""))
            .Answering(
                nameof(RecordingWhisparrClient.AttachOwnedFilesAsync), RecordingWhisparrClient.Json(200, "{}"))
            .Answering(
                nameof(IWhisparrClient.AddSceneAsync),
                RecordingWhisparrClient.Json(201, $$"""{"id":31,"path":"{{rootFolder}}/scene"}"""));
        return host;
    }
}
