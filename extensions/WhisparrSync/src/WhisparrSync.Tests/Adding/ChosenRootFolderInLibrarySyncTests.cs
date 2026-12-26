using System.Net.Http.Json;
using System.Text.Json;
using Cove.Core.Interfaces;
using WhisparrSync.Linking;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Adding;

// The library path /data has the same path in Whisparr, and Whisparr's root folders are folders
// inside it.
public sealed class ChosenRootFolderInLibrarySyncTests
{
    private const string LibraryPath = "/data";

    private const string Films = LibraryPath + "/films";

    private const string Series = LibraryPath + "/series";

    private const string FirstScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";

    private const string SecondScene = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private const string ThirdScene = "b4d1e7c0-5a62-4f19-9d3e-0c8a7f26b514";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // Where Cove builds the scene a folder of its own, that folder is in none of the root folders.
    [Theory]
    [InlineData(LibraryPath + "/new", Series, Series)]
    [InlineData(LibraryPath + "/new", null, Films)]
    [InlineData(Films + "/new", Series, Films)]
    [InlineData(Series + "/new", null, Series)]
    public async Task ASceneIsAddedAtTheRootFolderItsFileIsInAndOtherwiseAtTheChosenOne(
        string fileIn, string? chosen, string expected)
    {
        foreach (var canBuildAFolder in new[] { true, false })
        {
            await using var host = await HostAsync(chosen, Films, Series);
            host.TreeLinks.RefusesWrites = !canBuildAFolder;
            await SeedAsync(host, FirstScene, fileIn);

            await host.RunLibrarySyncAsync();

            var sent = Assert.Single(Adds(host)).Defaults!;
            Assert.Equal(expected, sent.RootFolderPath);
            Assert.Equal(canBuildAFolder, sent.EntityFolderPath is not null);
        }
    }

    [Fact]
    public async Task AFileInTheLibraryPathItselfIsAddedAtTheRootFolderThatIsThatPath()
    {
        await using var host = await HostAsync(Series, Films, Series, LibraryPath);
        await SeedAsync(host, FirstScene, LibraryPath + "/new");

        await host.RunLibrarySyncAsync();

        Assert.Equal(LibraryPath, Assert.Single(Adds(host)).Defaults!.RootFolderPath);
    }

    [Fact]
    public async Task AChosenRootFolderThatIsGoneStopsOnlyTheScenesNoFileDecidesOneFor()
    {
        await using var host = await HostAsync(Series, LibraryPath + "/clips", Films);
        await SeedAsync(host, FirstScene, Films + "/new");
        await SeedAsync(host, SecondScene, LibraryPath + "/new");
        await SeedAsync(host, ThirdScene, fileIn: null);

        var said = await host.RunLibrarySyncAsync();

        var added = Assert.Single(Adds(host));
        Assert.Equal(FirstScene, added.ForeignId);
        Assert.Equal(Films, added.Defaults!.RootFolderPath);
        Assert.StartsWith(
            "1 scene added, 2 not added to Whisparr. /data/series is no longer a root folder in Whisparr. "
                + "Choose another in Settings → Extensions → Whisparr Sync.",
            said,
            StringComparison.Ordinal);
    }

    // It is sent no add, so it needs no root folder of the settings.
    [Fact]
    public async Task ASceneWhisparrHasIsStillMovedToItsFolderWhereTheChosenRootFolderIsGone()
    {
        await using var host = await HostAsync(Series, Films);
        host.Client
            .Answering(
                nameof(IWhisparrClient.MoveEntityFolderAsync), RecordingWhisparrClient.Json(202, """{"id":31}"""))
            .HeldSceneCards[FirstScene] = new WhisparrHeldCard(true, true, 31, Films + "/A Scene");
        await SeedAsync(host, FirstScene, LibraryPath + "/new");

        await host.RunLibrarySyncAsync();

        Assert.Equal(
            TreePathGuard.EntityFolderIn(TreePathGuard.TreeRootUnder(LibraryPath)!, FirstScene),
            Assert.Single(
                host.Client.Acting,
                call => call.Verb == nameof(IWhisparrClient.MoveEntityFolderAsync)).EntityFolder);
    }

    private static IEnumerable<ActingCall> Adds(MonitorHost host)
        => host.Client.Acting.Where(call => call.Verb == nameof(IWhisparrClient.AddSceneAsync));

    private static async Task SeedAsync(MonitorHost host, string remoteId, string? fileIn)
    {
        var studioId = await host.SeedStudioAsync(null, null);
        var videoId = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, remoteId);
        if (fileIn is not null)
        {
            await host.SeedSceneFileAsync(videoId, fileIn);
        }
    }

    private static async Task<MonitorHost> HostAsync(string? chosen, params string[] rootFolders)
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

        if (chosen is not null)
        {
            var saved = await host.Http.PutAsJsonAsync(
                host.RouteUnder("/settings"),
                new { rootFolder = chosen, addChoicesAddress = MonitorHost.StoredAddress },
                TestCt);
            saved.EnsureSuccessStatusCode();
        }

        return host;
    }
}
