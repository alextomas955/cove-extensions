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

    [Fact]
    public async Task ManyItemsUpdatedAtOnce_AreRenamedOneAfterAnother()
    {
        const int Count = 5;
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        IReadOnlyList<int> ids;
        await using (var seed = shared.NewContext())
        {
            ids = await ExecutorTestSeed.SeedVideosAsync(seed, Count, i => (dir.Root, $"raw{i}.mkv", $"Film {i}"));
        }

        for (int i = 0; i < Count; i++)
        {
            File.WriteAllText(Path.Combine(dir.Root, $"raw{i}.mkv"), "bytes");
        }

        // The first rename is held here, inside its own run, while the others arrive.
        using var firstArrived = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int inside = 0, most = 0;
        var bus = new CapturingEventBus
        {
            OnPublish = () =>
            {
                most = Math.Max(most, Interlocked.Increment(ref inside));
                firstArrived.Set();
                release.Wait(TimeSpan.FromSeconds(30));
                Interlocked.Decrement(ref inside);
            },
        };
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext,
            new RenamerOptions { AutoRenamerOnUpdate = true, FilenameTemplate = "$title" },
            bus: bus);

        Task Update(int id) => Task.Run(() => ext.OnEventAsync(new ExtensionEvent("video.updated", "video", id)));
        var first = Update(ids[0]);
        Assert.True(firstArrived.Wait(TimeSpan.FromSeconds(30)), "the first rename never published its event");
        Task[] others = [.. ids.Skip(1).Select(Update)];
        SpinWait.SpinUntil(() => Volatile.Read(ref inside) > 1, TimeSpan.FromSeconds(1));
        release.Set();
        await Task.WhenAll([first, .. others]);

        Assert.Equal(1, most);
        Assert.Equal(
            Enumerable.Range(0, Count).Select(i => $"Film {i}.mkv"),
            Directory.GetFiles(dir.Root).Select(Path.GetFileName).Order());
    }

    // A rename job reports each item as updated. The user can undo the job while those updates still wait.
    [Fact]
    public async Task AnUpdateThatWaitsWhileItsItemIsUndone_DoesNotRenameItAgain_ButTheNextEditDoes()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        IReadOnlyList<int> ids;
        await using (var seed = shared.NewContext())
        {
            ids = await ExecutorTestSeed.SeedVideosAsync(seed, 2, i => (dir.Root, $"raw{i}.mkv", $"Film {i}"));
        }

        File.WriteAllText(Path.Combine(dir.Root, "raw0.mkv"), "bytes");
        File.WriteAllText(Path.Combine(dir.Root, "raw1.mkv"), "bytes");

        using var firstArrived = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var bus = new CapturingEventBus
        {
            OnPublish = () =>
            {
                firstArrived.Set();
                release.Wait(TimeSpan.FromSeconds(30));
            },
        };
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext,
            new RenamerOptions { AutoRenamerOnUpdate = true, FilenameTemplate = "$title" },
            bus: bus);
        var edited = new ExtensionEvent("video.updated", "video", ids[1]);

        var first = Task.Run(() => ext.OnEventAsync(new ExtensionEvent("video.updated", "video", ids[0])));
        Assert.True(firstArrived.Wait(TimeSpan.FromSeconds(30)), "the first rename never published its event");
        // Runs on this thread up to its wait, so it waits before the undo below.
        var waiting = ext.OnEventAsync(edited);
        Assert.False(waiting.IsCompleted);
        await ext.OnEventAsync(new ExtensionEvent(
            "video.updated", "video", ids[1],
            new Dictionary<string, object?> { ["entity"] = KindEvents.RestoredByUndo }));
        release.Set();
        await Task.WhenAll(first, waiting);

        Assert.True(File.Exists(Path.Combine(dir.Root, "raw1.mkv")), "the undone item was renamed again");

        await ext.OnEventAsync(edited);
        Assert.True(File.Exists(Path.Combine(dir.Root, "Film 1.mkv")));
    }
}
