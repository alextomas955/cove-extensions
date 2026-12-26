using System.Text.Json;
using Cove.Core.Interfaces;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// The library path /data has the same path in Whisparr, and Whisparr's root folders are folders
// inside it.
public sealed class RootFolderInLibrarySyncTests
{
    private const string LibraryPath = "/data";

    private const string Films = LibraryPath + "/films";

    private const string Series = LibraryPath + "/series";

    private const string Scene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    // Where Cove builds the scene a folder of its own, that folder is in none of the root folders.
    [Theory]
    [InlineData(LibraryPath + "/new", Films)]
    [InlineData(Films + "/new", Films)]
    [InlineData(Series + "/new", Series)]
    public async Task ASceneIsAddedAtTheRootFolderItsFileIsInAndOtherwiseAtTheFirstOneInTheLibraryPath(
        string fileIn, string expected)
    {
        foreach (var canBuildAFolder in new[] { true, false })
        {
            await using var host = await HostAsync(Films, Series);
            host.TreeLinks.RefusesWrites = !canBuildAFolder;
            await SeedAsync(host, fileIn);

            await host.RunLibrarySyncAsync();

            var sent = Assert.Single(Adds(host)).Defaults!;
            Assert.Equal(expected, sent.RootFolderPath);
            Assert.Equal(canBuildAFolder, sent.EntityFolderPath is not null);
        }
    }

    [Fact]
    public async Task AFileInTheLibraryPathItselfIsAddedAtTheRootFolderThatIsThatPath()
    {
        await using var host = await HostAsync(Films, Series, LibraryPath);
        await SeedAsync(host, LibraryPath + "/new");

        await host.RunLibrarySyncAsync();

        Assert.Equal(LibraryPath, Assert.Single(Adds(host)).Defaults!.RootFolderPath);
    }

    private static IEnumerable<ActingCall> Adds(MonitorHost host)
        => host.Client.Acting.Where(call => call.Verb == nameof(IWhisparrClient.AddSceneAsync));

    private static async Task SeedAsync(MonitorHost host, string fileIn)
    {
        var studioId = await host.SeedStudioAsync(null, null);
        var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, Scene);
        await host.SeedSceneFileAsync(videoId, fileIn);
    }

    private static async Task<MonitorHost> HostAsync(params string[] rootFolders)
    {
        var host = await MonitorHost.CreateAsync(
            libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = LibraryPath }] });
        host.Client
            .Answering(
                nameof(IWhisparrClient.ReadRootFoldersAsync),
                RecordingWhisparrClient.Json(
                    200,
                    JsonSerializer.Serialize(
                        rootFolders.Select((path, index) => new { id = index + 1, path, accessible = true }))))
            .Answering(
                nameof(IWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(201, """{"id":31}"""))
            .Answering(
                nameof(RecordingWhisparrClient.AttachOwnedFilesAsync), RecordingWhisparrClient.Json(200, "{}"));

        return host;
    }
}
