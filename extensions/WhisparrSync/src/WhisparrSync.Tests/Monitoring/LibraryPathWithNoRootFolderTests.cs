using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// Whisparr imports a file it cannot hard link by copying it, and reports a successful import. A
// library folder that shares no first folder with a root folder can be on another drive. So a file in
// one is linked for Whisparr and never handed to it.
public sealed class LibraryPathWithNoRootFolderTests
{
    private const string NoRootFolder =
        "Whisparr has no root folder for /data2. Add one in Whisparr's Settings → Media Management.";

    [Fact]
    public async Task ASyncAddsAndImportsOnlyTheSceneARootFolderCanTakeAndNamesTheOtherLibraryFolder()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        await AddSceneAsync(host, "/data2", ExampleLibrary.OtherScene);

        var ending = await SyncAsync(host);

        Assert.Equal(
            ExampleLibrary.OwnedScene,
            Assert.Single(host.Whisparr.Writes, sent => sent.Route == "movie").Json!["foreignId"]!.GetValue<string>());
        Assert.StartsWith(
            WhisparrDouble.RootFolder + "/", Assert.Single(ImportedPaths(host)), StringComparison.Ordinal);
        Assert.Equal(
            "1 scene added, 1 not added to Whisparr. 2 folders created, 2 files linked, "
                + "1 imported by Whisparr. " + NoRootFolder,
            ending);
    }

    [Fact]
    public async Task ASceneWhisparrHoldsWithNoFileGetsNoImportFromSuchALibraryFolder()
    {
        await using var host = await StartAsync();
        await AddSceneAsync(host, "/data2", ExampleLibrary.OwnedScene);
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio));

        var ending = await SyncAsync(host);

        Assert.Empty(ImportedPaths(host));
        Assert.Equal(
            "Nothing was added. 1 scene already in Whisparr. 1 folder created, 1 file linked, "
                + "0 imported by Whisparr. " + NoRootFolder,
            ending);
    }

    [Fact]
    public async Task ASyncWhoseLookupsGetNoAnswerInSuchALibraryFolderStops()
    {
        await using var host = await StartAsync();
        var folder = host.AddLibraryFolder("/data2");
        for (var number = 1; number <= 5; number++)
        {
            var scene = await host.Library.SceneAsync("33333333-3333-4333-8333-33333333334" + number);
            await host.AddFileAsync($"{folder}/{number}/scene.mp4", scene);
        }

        await StatePathAsync(host, folder, "/data2");
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Post, "movie/list");

        var ending = await SyncAsync(host);

        Assert.Contains("then Whisparr stopped answering", ending, StringComparison.Ordinal);
        Assert.Equal(
            3,
            host.Whisparr.Requests.Where(sent => sent.Route == "movie/list")
                .DistinctBy(sent => sent.Json!.ToJsonString()).Count());
    }

    // Neither folder is inside the other, and one drive is mounted at the folder that holds both.
    [Fact]
    public async Task AFileBesideTheRootFolderInOneFirstFolderIsStillImportedFromItsLink()
    {
        await using var host = await StartAsync();
        await AddSceneAsync(host, "/config/clips", ExampleLibrary.OwnedScene);

        await SyncAsync(host);

        Assert.Equal(
            WhisparrDouble.RootFolder,
            Assert.Single(host.Whisparr.Writes, sent => sent.Route == "movie").Json!["rootFolderPath"]!
                .GetValue<string>());
        Assert.StartsWith("/config/clips/", Assert.Single(ImportedPaths(host)), StringComparison.Ordinal);
    }

    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await WhisparrSyncHost.StartAsync();
        await host.FinishSetupAsync();
        return host;
    }

    private static async Task AddSceneAsync(WhisparrSyncHost host, string instancePath, string foreignId)
    {
        host.Whisparr.Knows(foreignId, ExampleLibrary.Studio);
        var folder = host.AddLibraryFolder(instancePath);
        await host.AddFileAsync(folder + "/new/other.mp4", await host.Library.SceneAsync(foreignId));
        await StatePathAsync(host, folder, instancePath);
    }

    // Cove finds where Whisparr sees a library folder on its own only inside a root folder.
    private static Task<JsonObject> StatePathAsync(WhisparrSyncHost host, string folder, string instancePath)
        => host.PutAsync<JsonObject>("addressing/folder-mappings", new { coveRoot = folder, instancePath });

    private static async Task<string> SyncAsync(WhisparrSyncHost host)
    {
        await host.PostAsync<JobEnqueued>("sync/run", new { alsoMonitor = false });
        return (await host.RunJobsAsync()).Summaries[^1];
    }

    private static IEnumerable<string> ImportedPaths(WhisparrSyncHost host)
        => host.Whisparr.Commands
            .Where(command => command["name"]!.GetValue<string>() == "ManualImport")
            .SelectMany(command => command["body"]!["files"]!.AsArray())
            .Select(file => file!["path"]!.GetValue<string>());
}
