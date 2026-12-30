using Cove.Plugins;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Events;

public sealed class AutoRenamerUndoTests
{
    [Fact]
    public async Task AnUndo_IsNotRenamedAgain_AndALaterEditStillIs()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folder = dir.Root.Replace('\\', '/');
        // Two files, because an undo reports the item once for each of them.
        var (folderId, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(db, folder, "raw.mkv", "My Film");
        await ExecutorTestSeed.SeedAdditionalFileAsync(db, folderId, videoId, "raw.mp4");
        dir.Touch("raw.mkv", "one");
        dir.Touch("raw.mp4", "two");

        var bus = new CapturingEventBus();
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(
            db, new RenamerOptions { AutoRenamerOnUpdate = true, FilenameTemplate = "$title" }, bus, folder);
        var edit = new ExtensionEvent("video.updated", "video", videoId);

        await ext.OnEventAsync(edit);
        await DeliverPublishedAsync(ext, bus);
        Assert.Equal(["My Film.mkv", "My Film.mp4"], NamesIn(dir));

        await ext.UndoAsync(
            FakePrincipalAccessor.WithPermissions("videos.read", "videos.write"),
            new RecordingAuthorizationService(), default);
        Assert.Equal(2, bus.Published.Count);
        await DeliverPublishedAsync(ext, bus);
        Assert.Equal(["raw.mkv", "raw.mp4"], NamesIn(dir));

        await ext.OnEventAsync(edit);
        Assert.Equal(["My Film.mkv", "My Film.mp4"], NamesIn(dir));
    }

    private static async Task DeliverPublishedAsync(RenamerHost ext, CapturingEventBus bus)
    {
        int published = bus.Published.Count;
        for (int i = 0; i < published; i++)
        {
            await ext.OnEventAsync(bus.DeliveredVideoUpdate(i));
        }

        bus.Published.Clear();
    }

    private static IEnumerable<string?> NamesIn(TempDir dir) =>
        Directory.GetFiles(dir.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal);
}
