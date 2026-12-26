using Cove.Core.Entities;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Import;

// A second download for a scene that has a file. Whisparr has deleted its earlier file by then.
public sealed class UpgradePathTests
{
    private const string Root = WhisparrDouble.RootFolder;

    private const string Scene = ExampleLibrary.OtherScene;

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The file in the other folder answers the same as a deleted one while its drive is not connected.
    // Cove played the deleted one, and never moves off it by itself.
    [Fact]
    public async Task ByDefaultOnlyAFileGoneFromTheFolderOfTheUpgradeLeavesTheScene()
    {
        await using var host = await StartAsync(UpgradeBehavior.Add);
        var folder = Folder(host);
        var scene = await host.Library.SceneAsync(Scene);
        await host.Library.FileAsync(folder + "/scene/deleted.mp4", scene);
        await host.AddFileAsync(folder + "/scene/kept.mp4", scene);
        await host.Library.FileAsync(folder + "/elsewhere/unreadable.mp4", scene);

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + "/scene/upgrade.mp4", Now));

        Assert.Equal(
            [
                new(folder + "/elsewhere/unreadable.mp4", scene),
                new(folder + "/scene/deleted.mp4", null),
                new(folder + "/scene/kept.mp4", scene),
                new(folder + "/scene/upgrade.mp4", scene),
            ],
            await FilesAsync(host));
        Assert.Equal(folder + "/scene/upgrade.mp4", await PlayedAsync(host, scene));
    }

    // Cove plays a scene's primary file. Renamer can have renamed the upgrade before the earlier file is
    // taken off the scene.
    [Theory]
    [InlineData(null)]
    [InlineData("A Title.mp4")]
    public async Task WithReplaceTheUpgradeIsTheOneFileOfTheSceneAndTheOneCovePlays(string? renamedTo)
    {
        await using var host = await StartAsync(UpgradeBehavior.Replace);
        var folder = Folder(host);
        var scene = await host.Library.SceneAsync(Scene);
        var earlier = await host.AddFileAsync(folder + "/first/earlier.mp4", scene);
        if (renamedTo is not null)
        {
            host.Scans.Announcing = file =>
                host.Library.ChangeAsync<VideoFile>(file, row => row.Basename = renamedTo);
        }

        await host.DeliverTakenAsync(host.Whisparr.Downloads(Scene, Root + "/second/upgrade.mp4", Now));

        var upgrade = folder + "/second/" + (renamedTo ?? "upgrade.mp4");
        Assert.Equal([new(earlier, null), new(upgrade, scene)], await FilesAsync(host));
        Assert.Equal(upgrade, await PlayedAsync(host, scene));
        Assert.Equal(1, (await host.VideoAsync(scene)).FileCount);
        Assert.True(File.Exists(earlier));
    }

    [Fact]
    public async Task WithReplaceAFileThatIsReportedAgainStaysOnItsScene()
    {
        await using var host = await StartAsync(UpgradeBehavior.Replace);
        var delivery = host.Whisparr.Downloads(Scene, Root + "/first/scene.mp4", Now);
        await host.DeliverTakenAsync(delivery);
        var files = await host.FilesAsync();

        await host.DeliverTakenAsync(delivery);

        Assert.Equal(files, await host.FilesAsync());
    }

    // Cove's importer cannot take a file it has on no scene unless it is told which one it is for.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFileTakenOffItsSceneGoesBackOnItOrIsListedWhereNoSceneIsKnown(bool known)
    {
        await using var host = await StartAsync(UpgradeBehavior.Replace);
        var folder = Folder(host);
        var delivery = host.Whisparr.Downloads(Scene, Root + "/first/scene.mp4", Now);
        await host.Library.FileAsync(folder + "/first/scene.mp4");
        var scene = known ? await host.Library.SceneAsync(Scene) : (int?)null;

        await host.DeliverTakenAsync(delivery);

        Assert.Equal([new(folder + "/first/scene.mp4", scene)], await FilesAsync(host));
        Assert.Equal(
            known ? [] : [("", Root + "/first/scene.mp4", ImportRefusalCause.HeldWithoutScene)],
            await host.RefusedAsync());
    }

    private static async Task<WhisparrSyncHost> StartAsync(UpgradeBehavior behavior)
    {
        var host = await WhisparrSyncHost.StartAsync();
        await host.FinishSetupAsync();
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with { UpgradeBehavior = behavior });
        return host;
    }

    private static string Folder(WhisparrSyncHost host) => host.Configuration.CovePaths.Single().Path;

    // Without the file every finished setup starts with.
    private static async Task<IEnumerable<LibraryFile>> FilesAsync(WhisparrSyncHost host)
        => (await host.FilesAsync()).Where(file => file.Path != Folder(host) + "/held/scene.mp4");

    private static async Task<string> PlayedAsync(WhisparrSyncHost host, int scene)
    {
        await using var db = host.NewContext();
        return (await db.FindAsync<VideoFile>([(await host.VideoAsync(scene)).PrimaryFileId!.Value], Ct))!.Path;
    }
}
