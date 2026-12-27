using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Events;

// Every save raises another update event for the same entity.
public sealed class AutoRenamerChainTests
{
    // A settled item needs one round.
    private const int MaxGenerations = 12;

    // Returns the number of rounds until one raises nothing.
    private static async Task<int> DeliverUntilSettledAsync(
        RenamerHost ext, CapturingEventBus bus, int videoId)
    {
        int delivered = 0;
        int generations = 0;
        while (delivered < bus.Published.Count && generations < MaxGenerations)
        {
            generations++;
            int frontier = bus.Published.Count;
            for (; delivered < frontier; delivered++)
            {
                await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));
            }
        }

        return generations;
    }

    private static Task<int> CountBatchesAsync(DbContext db) =>
        db.Set<RevertBatchEntity>().AsNoTracking().CountAsync();

    [Fact]
    public async Task FlagOn_NameDiffers_RenamesOnce_AndALaterEditOfTheRenamedItemOpensNoBatch()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw.mkv", "My Film");
        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");

        var options = new RenamerOptions { AutoRenamerOnUpdate = true, FilenameTemplate = "$title" };
        var bus = new CapturingEventBus();
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, options, bus);

        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));

        Assert.True(File.Exists(Path.Combine(dir.Root, "My Film.mkv")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "raw.mkv")));
        var (basenameAfterFirst, _) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal("My Film.mkv", basenameAfterFirst);
        Assert.Single(bus.Published);

        Assert.Equal(1, await DeliverUntilSettledAsync(ext, bus, videoId));

        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));

        var (basenameAfterEdit, _) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal("My Film.mkv", basenameAfterEdit);
        Assert.Single(bus.Published);
        Assert.Equal(1, await CountBatchesAsync(db));
    }

    [Fact]
    public async Task FlagOn_TwoFilesRenderingOneTarget_ChainReachesAFixedPoint()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderFwd = dir.Root.Replace('\\', '/');
        var (folderId, videoId, firstId) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderFwd, "raw.mkv", "My Film");
        int secondId = await ExecutorTestSeed.SeedAdditionalFileAsync(db, folderId, videoId, "extra.mkv");

        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "one");
        File.WriteAllText(Path.Combine(dir.Root, "extra.mkv"), "two");

        var options = new RenamerOptions
        {
            AutoRenamerOnUpdate = true,
            FilenameTemplate = "$title",
        };
        var bus = new CapturingEventBus();
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, options, bus, folderFwd);

        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));
        int generations = await DeliverUntilSettledAsync(ext, bus, videoId);

        Assert.True(
            bus.Published.Count == 2 && generations == 1,
            $"the chain kept going: {bus.Published.Count} events across {generations} generations,"
                + $" leaving {string.Join(", ", Directory.GetFiles(dir.Root).Select(Path.GetFileName).Order())}");

        // Written out. A name from the planner would agree with the code under test.
        Assert.True(File.Exists(Path.Combine(dir.Root, "My Film.mkv")));
        Assert.True(File.Exists(Path.Combine(dir.Root, "My Film (1).mkv")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "raw.mkv")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "extra.mkv")));

        var (firstBasename, _) = await ExecutorTestSeed.ReadFileAsync(db, firstId);
        var (secondBasename, _) = await ExecutorTestSeed.ReadFileAsync(db, secondId);
        Assert.Equal("My Film.mkv", firstBasename);
        Assert.Equal("My Film (1).mkv", secondBasename);
    }

    [Fact]
    public async Task FlagOn_TitlelessMultiFileItem_RenamesOnce_ThenTheChainStops()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderFwd = dir.Root.Replace('\\', '/');
        var (folderId, videoId, mkvFileId) = await ExecutorTestSeed.SeedVideoAsync(
            db, folderFwd, "raw clip.mkv", title: null!,
            date: new DateOnly(2021, 3, 14), height: 2160, width: 3840);
        int mp4FileId = await ExecutorTestSeed.SeedAdditionalFileAsync(
            db, folderId, videoId, "raw clip.mp4", height: 2160, width: 3840);

        File.WriteAllText(Path.Combine(dir.Root, "raw clip.mkv"), "one");
        File.WriteAllText(Path.Combine(dir.Root, "raw clip.mp4"), "two");

        var options = new RenamerOptions
        {
            AutoRenamerOnUpdate = true,
            // With "$title" alone the derived title equals the stem, and nothing would act.
            FilenameTemplate = "{$date - }$title{ [$resolution]}",
            FilenameAsTitle = true,
        };
        var bus = new CapturingEventBus();
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, options, bus, folderFwd);

        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));
        int generations = await DeliverUntilSettledAsync(ext, bus, videoId);

        Assert.True(
            bus.Published.Count == 2 && generations == 1,
            $"the chain kept going: {bus.Published.Count} events across {generations} generations,"
                + $" leaving {string.Join(", ", Directory.GetFiles(dir.Root).Select(Path.GetFileName).Order())}");

        Assert.True(File.Exists(Path.Combine(dir.Root, "2021-03-14 - raw clip [4K].mkv")));
        Assert.True(File.Exists(Path.Combine(dir.Root, "2021-03-14 - raw clip [4K].mp4")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "raw clip.mkv")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "raw clip.mp4")));

        var (mkvBasename, _) = await ExecutorTestSeed.ReadFileAsync(db, mkvFileId);
        var (mp4Basename, _) = await ExecutorTestSeed.ReadFileAsync(db, mp4FileId);
        Assert.Equal("2021-03-14 - raw clip [4K].mkv", mkvBasename);
        Assert.Equal("2021-03-14 - raw clip [4K].mp4", mp4Basename);

        Assert.Equal("raw clip", await ExecutorTestSeed.ReadVideoTitleAsync(db, videoId));
    }
}
