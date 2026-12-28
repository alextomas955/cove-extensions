using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Events;

public sealed class AutoRenamerGateTests
{
    [Fact]
    public async Task FlagOff_FiringUpdated_PerformsNoRename_NoEvents()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw.mkv", "My Film");
        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");

        var options = new RenamerOptions { AutoRenamerOnUpdate = false, FilenameTemplate = "$title" };
        var bus = new CapturingEventBus();
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, options, bus);

        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));

        var (basename, _) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal("raw.mkv", basename);
        Assert.True(File.Exists(Path.Combine(dir.Root, "raw.mkv")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "My Film.mkv")));
        Assert.Empty(bus.Published);
    }

    [Fact]
    public async Task FlagOn_GatedItem_PerformsNoRename_AndOpensNoUndoBatch()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw.mkv", title: "");
        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");

        // The filename fallback would supply the title.
        var options = new RenamerOptions
        {
            AutoRenamerOnUpdate = true,
            RequiredFields = ["title"],
            FilenameAsTitle = false,
        };
        var bus = new CapturingEventBus();
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, options, bus);

        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));

        var (basename, _) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal("raw.mkv", basename);
        Assert.True(File.Exists(Path.Combine(dir.Root, "raw.mkv")));
        Assert.Empty(bus.Published);

        // A batch would show that the hook went on to the executor.
        Assert.Equal(0, await db.Set<RevertBatchEntity>().AsNoTracking().CountAsync());
    }
}
