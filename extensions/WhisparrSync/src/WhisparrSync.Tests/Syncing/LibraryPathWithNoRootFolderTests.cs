using System.Net;
using System.Text.Json.Nodes;
using Cove.Core.Interfaces;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Syncing;

// Whisparr takes a file only in a folder of one of its root folders.
public sealed class LibraryPathWithNoRootFolderTests
{
    private const string NoRootFolder =
        "Whisparr has no root folder for /data2. Add one in Whisparr's Settings → Media Management.";

    [Fact]
    public async Task ASyncAddsAndImportsOnlyTheSceneARootFolderCanTakeAndNamesTheOtherLibraryFolder()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        await AddSceneAsync(host, "/data2", ExampleLibrary.OtherScene);

        var ending = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.Equal(
            ExampleLibrary.OwnedScene,
            Assert.Single(host.Whisparr.Writes, sent => sent.Route == "movie").Json!["foreignId"]!.GetValue<string>());
        Assert.StartsWith(
            WhisparrDouble.RootFolder + "/", Assert.Single(ImportedPaths(host)), StringComparison.Ordinal);
        Assert.Equal(
            "1 scene added, 1 not added to Whisparr. 1 file linked. " + NoRootFolder,
            ending);
    }

    [Fact]
    public async Task ASelectionOfTwoScenesInSuchALibraryFolderNamesItOnce()
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        await AddSceneAsync(host, "/data2", ExampleLibrary.OtherScene);
        await AddSceneAsync(host, "/data2", "33333333-3333-4333-8333-333333333333");
        await host.PostAsync<JsonObject>("scenes/batch", new { entityType = "video", verb = "sync", coveIds = new[] { 2, 3 } });

        var ending = (await host.RunJobsAsync()).Summaries[^1];

        Assert.Equal("Nothing was added. 2 scenes skipped.\n" + NoRootFolder, ending);
    }

    [Fact]
    public async Task ASceneWhisparrHoldsWithNoFileGetsNoImportFromSuchALibraryFolder()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        await AddSceneAsync(host, "/data2", ExampleLibrary.OwnedScene);
        host.Whisparr.Holds(host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio));

        var ending = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.Empty(ImportedPaths(host));
        Assert.Equal(
            "Nothing was added. 1 scene already in Whisparr. " + NoRootFolder,
            ending);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASyncWhoseLookupsGetNoListInSuchALibraryFolderStops(bool lost)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var folder = host.AddLibraryFolder("/data2");
        for (var number = 1; number <= 5; number++)
        {
            var scene = await host.Library.SceneAsync("33333333-3333-4333-8333-33333333334" + number);
            await host.AddFileAsync($"{folder}/{number}/scene.mp4", scene);
        }

        await StatePathAsync(host, folder, "/data2");
        if (lost)
        {
            host.Whisparr.LosesTheConnectionOn(HttpMethod.Post, "movie/list");
        }
        else
        {
            host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "movie/list")
                ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
                : null;
        }

        var ending = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.Contains("then Whisparr stopped answering", ending, StringComparison.Ordinal);
        Assert.Equal(
            3,
            host.Whisparr.Requests.Where(sent => sent.Route == "movie/list")
                .DistinctBy(sent => sent.Json!.ToJsonString()).Count());
    }

    // A scene comes with its first folder in path order, which here is the one Whisparr cannot use.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASceneWithACopyInAnotherLibraryFolderIsImportedFromThatOne(bool seenByWhisparr)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio);
        var unusable = host.AddLibraryFolder("/data2", prefix: "a-whisparrsync-");
        var scene = await host.Library.SceneAsync(ExampleLibrary.OwnedScene);
        await host.AddFileAsync(unusable + "/new/scene.mp4", scene);
        await host.AddFileAsync(host.LibraryFolder + "/new/copy.mp4", scene);
        if (seenByWhisparr)
        {
            await StatePathAsync(host, unusable, "/data2");
        }

        var ending = (await host.SyncLibraryAsync()).Summaries[^1];

        Assert.Equal([WhisparrDouble.RootFolder + "/new/copy.mp4"], ImportedPaths(host));
        Assert.Equal("1 scene added. 1 file linked.", ending);
    }

    // Whisparr sees the outer library folder only. The first file under it is in the inner one.
    [Fact]
    public async Task ACopyIsFoundPastTheFilesOfALibraryFolderInsideTheUsableOne()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        host.Whisparr.Knows(ExampleLibrary.OwnedScene, ExampleLibrary.Studio);
        var inner = host.LibraryFolder + "/a";
        host.Configuration.CovePaths.Add(new CovePath { Path = inner });
        var scene = await host.Library.SceneAsync(ExampleLibrary.OwnedScene);
        await host.AddFileAsync(inner + "/scene.mp4", scene);
        await host.AddFileAsync(host.LibraryFolder + "/z/copy.mp4", scene);

        await host.SyncLibraryAsync();

        Assert.Equal([WhisparrDouble.RootFolder + "/z/copy.mp4"], ImportedPaths(host));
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

    private static IEnumerable<string> ImportedPaths(WhisparrSyncHost host)
        => host.Whisparr.Commands
            .Where(command => command["name"]!.GetValue<string>() == "ManualImport")
            .SelectMany(command => command["body"]!["files"]!.AsArray())
            .Select(file => file!["path"]!.GetValue<string>());
}
