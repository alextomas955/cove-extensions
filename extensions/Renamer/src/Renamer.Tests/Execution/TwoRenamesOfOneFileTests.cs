using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution;

// A program that has the old file open keeps it on disk after a move to another drive, so a second rename finds
// a file at the old path until the row has changed.
public sealed class TwoRenamesOfOneFileTests
{
    public enum SecondStarts
    {
        AfterTheRead,
        BeforeTheMove,
        BeforeTheSave,
    }

    [Theory]
    [InlineData(SecondStarts.AfterTheRead)]
    [InlineData(SecondStarts.BeforeTheMove)]
    [InlineData(SecondStarts.BeforeTheSave)]
    public async Task ASecondRenameWhileTheFirstIsNotSaved_LeavesNoCopyThatCoveDoesNotList(SecondStarts when)
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        await using var db = shared.NewContext();
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(
            db, dir.Root.Replace('\\', '/'), "raw.mkv", "Film");
        dir.Touch("raw.mkv", "bytes");
        var second = await RenameAsync(shared, videoId, "$title 2");
        var port = new BusyDataPort(db, when, () => WithOldCopyAsync(dir, "raw.mkv", second));
        var options = new RenamerOptions { FilenameTemplate = "$title" };
        var plan = await new RenamerPlanner(new CoveRenamerDataPort(db))
            .PlanAsync(RenamerFileKind.Video, videoId, options, default);

        await new RenamerExecutor(port, new CapturingEventBus(), new CoveRevertJournal(db), "first")
            .ExecuteAsync(plan, options);

        await AssertOnlyListedAsync(shared, dir, "raw.mkv", [fileId]);
    }

    [Theory]
    [InlineData(SecondStarts.AfterTheRead)]
    [InlineData(SecondStarts.BeforeTheMove)]
    [InlineData(SecondStarts.BeforeTheSave)]
    public async Task ARenameWhileAnUndoIsNotSaved_LeavesNoCopyThatCoveDoesNotList(SecondStarts when)
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        await using var db = shared.NewContext();
        string folder = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, folder, "Film.mkv", "Film");
        dir.Touch("Film.mkv", "bytes");
        var second = await RenameAsync(shared, videoId, "$title 2");
        var port = new BusyDataPort(db, when, () => WithOldCopyAsync(dir, "Film.mkv", second));

        await new UndoReplayer(port, new CapturingEventBus()).RevertAsync(new RevertBatch(
            "first", RenamerFileKind.Video, [new RevertRow("first", 1, videoId, fileId, folder + "/raw.mkv", "")]));

        await AssertOnlyListedAsync(shared, dir, "Film.mkv", [fileId]);
    }

    [Fact]
    public async Task ARenameBetweenTwoFilesOfAnUndo_LeavesNoCopyThatCoveDoesNotList()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        await using var db = shared.NewContext();
        string folder = dir.Root.Replace('\\', '/');
        var (folderId, videoId, mkv) = await ExecutorTestSeed.SeedVideoAsync(db, folder, "Film.mkv", "Film");
        int avi = await ExecutorTestSeed.SeedAdditionalFileAsync(db, folderId, videoId, "Film.avi");
        dir.Touch("Film.mkv", "bytes");
        dir.Touch("Film.avi", "bytes");
        var second = await RenameAsync(shared, videoId, "$title 2");
        var bus = new CapturingEventBus();
        bus.OnPublish = () =>
        {
            if (bus.Published.Count == 1)
            {
                WithOldCopyAsync(dir, "Film.mkv", second).GetAwaiter().GetResult();
            }
        };

        await new UndoReplayer(new CoveRenamerDataPort(db), bus).RevertAsync(new RevertBatch(
            "first", RenamerFileKind.Video,
            [
                new RevertRow("first", 2, videoId, avi, folder + "/raw.avi", ""),
                new RevertRow("first", 1, videoId, mkv, folder + "/raw.mkv", ""),
            ]));

        await AssertOnlyListedAsync(shared, dir, "Film.mkv", [mkv, avi]);
    }

    // Every newer row of the file is removed with the row of the undo. A rename in between would lose its own.
    [Fact]
    public async Task ARenameOfARestoredFile_IsRefusedUntilTheRowOfTheUndoIsRetired()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        await using var db = shared.NewContext();
        string folder = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, folder, "Film.mkv", "Film");
        dir.Touch("Film.mkv", "bytes");

        var undone = await new UndoReplayer(new CoveRenamerDataPort(db), new CapturingEventBus()).RevertAsync(
            new RevertBatch(
                "first", RenamerFileKind.Video, [new RevertRow("first", 1, videoId, fileId, folder + "/raw.mkv", "")]),
            async _ => await (await RenameAsync(shared, videoId, "$title 2"))());

        Assert.Equal(1, undone.Undone);
        Assert.Equal(["raw.mkv"], Directory.GetFiles(dir.Root).Select(f => Path.GetFileName(f)));

        await (await RenameAsync(shared, videoId, "$title 2"))();
        Assert.Equal(["Film 2.mkv"], Directory.GetFiles(dir.Root).Select(f => Path.GetFileName(f)));
    }

    // Planned now, so that it is a rename that was already on its way.
    private static async Task<Func<Task>> RenameAsync(SharedCacheSqlite shared, int videoId, string template)
    {
        var options = new RenamerOptions { FilenameTemplate = template };
        await using var planDb = shared.NewContext();
        var plan = await new RenamerPlanner(new CoveRenamerDataPort(planDb))
            .PlanAsync(RenamerFileKind.Video, videoId, options, default);
        return async () =>
        {
            await using var db = shared.NewContext();
            await new RenamerExecutor(
                new CoveRenamerDataPort(db), new CapturingEventBus(), new CoveRevertJournal(db), "second")
                .ExecuteAsync(plan, options);
        };
    }

    private static async Task WithOldCopyAsync(TempDir dir, string old, Func<Task> rename)
    {
        dir.Touch(old, "bytes");
        await rename();
        dir.Touch(old, "bytes");
    }

    private static async Task AssertOnlyListedAsync(
        SharedCacheSqlite shared, TempDir dir, string oldCopy, int[] fileIds)
    {
        await using var read = shared.NewContext();
        var listed = await read.Set<VideoFile>().AsNoTracking()
            .Where(f => fileIds.Contains(f.Id)).Select(f => f.Basename).ToListAsync();
        Assert.Equal(
            listed.Append(oldCopy).Distinct().Order(StringComparer.Ordinal),
            Directory.GetFiles(dir.Root).Select(f => Path.GetFileName(f)).Append(oldCopy).Distinct()
                .Order(StringComparer.Ordinal));
    }

    // Runs the other rename once, at the chosen point of this one.
    private sealed class BusyDataPort(DbContext db, SecondStarts when, Func<Task> second) : CoveRenamerDataPort(db)
    {
        private Func<Task>? _second = second;

        public override async Task<RenamerEntity?> LoadEntityAsync(
            RenamerFileKind kind, int entityId, CancellationToken ct = default)
        {
            var read = await base.LoadEntityAsync(kind, entityId, ct);
            await StartSecondAsync(SecondStarts.AfterTheRead);
            return read;
        }

        public override async Task<bool> CollisionExistsAsync(
            int folderId, string basename, int selfFileId, CancellationToken ct = default)
        {
            await StartSecondAsync(SecondStarts.BeforeTheMove);
            return await base.CollisionExistsAsync(folderId, basename, selfFileId, ct);
        }

        public override async Task<string> ApplyAndSaveAsync(
            RenamerFileMutation mutation, CancellationToken ct = default)
        {
            await StartSecondAsync(SecondStarts.BeforeTheSave);
            return await base.ApplyAndSaveAsync(mutation, ct);
        }

        private async Task StartSecondAsync(SecondStarts now)
        {
            if (now == when && Interlocked.Exchange(ref _second, null) is { } start)
            {
                await start();
            }
        }
    }
}
