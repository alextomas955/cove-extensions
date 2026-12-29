using Cove.Core.Entities;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Jobs;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;


namespace Renamer.Tests.Jobs;

[Collection(SubstDriveScope.CollectionName)]
public sealed class ChunkedRenameTests
{
    private static readonly AllowedIds AllowAll = (_, ids, _) => Task.FromResult(ids);

    private static async Task SeedVideosAsync(DbContext db, string dirRoot, int count)
    {
        string folderPath = dirRoot.Replace('\\', '/');
        await ExecutorTestSeed.SeedVideosAsync(db, count, i => (folderPath, $"raw {i}.mkv", $"Film {i}"));
        for (int i = 0; i < count; i++)
        {
            File.WriteAllText(Path.Combine(dirRoot, $"raw {i}.mkv"), $"bytes-{i}");
        }
    }

    [Fact]
    public async Task AKindWalkedInChunks_RenamesEveryEntity_AndOpensOneBatchPerChunkUnderOneOperation()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        const int entities = 5;
        await using (var seedDb = shared.NewContext())
        {
            await SeedVideosAsync(seedDb, dir.Root, entities);
        }

        var options = new RenamerOptions { FilenameTemplate = "$title" };
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(shared.NewContext, options);
        var progress = new FakeJobProgress();

        await ext.RunRenamerKindAsync(
            new RenameRun(
                RenamerFileKind.Video, entities, "op", options, ChunkEntities: 2),
            AllowAll, progress, default);

        for (int i = 0; i < entities; i++)
        {
            Assert.True(File.Exists(Path.Combine(dir.Root, $"Film {i}.mkv")), $"Film {i}.mkv missing");
            Assert.False(File.Exists(Path.Combine(dir.Root, $"raw {i}.mkv")), $"raw {i}.mkv left behind");
        }

        await using var readDb = shared.NewContext();
        var batches = await readDb.Set<RevertBatchEntity>().AsNoTracking().ToListAsync();

        Assert.Equal(3, batches.Count);
        Assert.All(batches, b => Assert.Equal("op", b.OperationId));
        Assert.Equal(entities, batches.Sum(b => b.OriginalCount));
        Assert.Equal(1d, progress.LastPercent);
    }

    [Fact]
    public async Task AMultiChunkRun_SweepsRetentionOnce_NotOncePerChunk()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        const int entities = 5;
        await using (var seedDb = shared.NewContext())
        {
            await SeedVideosAsync(seedDb, dir.Root, entities);
        }

        var options = new RenamerOptions { FilenameTemplate = "$title" };
        var interceptor = new CommandCountingInterceptor();
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            () => shared.NewContext(interceptor), options);
        var progress = new FakeJobProgress();

        // The purge covers every batch in the table, so once for the run is enough.
        await ext.RunRenamerKindAsync(
            new RenameRun(
                RenamerFileKind.Video, entities, "op", options, ChunkEntities: 2),
            AllowAll, progress, default);

        await using var readDb = shared.NewContext();
        Assert.Equal(3, await readDb.Set<RevertBatchEntity>().AsNoTracking().CountAsync());
        Assert.Equal(1, interceptor.DeletesAgainst("renamer_revert_batches"));
        Assert.Equal(1d, progress.LastPercent);
    }

    private sealed class CancelAtProgress(CancellationTokenSource cts, double threshold) : IJobProgress
    {
        public void Report(double percent, string? message = null)
        {
            if (percent >= threshold)
            {
                cts.Cancel();
            }
        }
    }

    [Fact]
    public async Task CancellationBetweenChunks_KeepsTheFinishedChunk_AndNeverRunsTheNextOne()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        const int entities = 4;
        await using (var seedDb = shared.NewContext())
        {
            await SeedVideosAsync(seedDb, dir.Root, entities);
        }

        var options = new RenamerOptions { FilenameTemplate = "$title" };
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(shared.NewContext, options);
        using var cts = new CancellationTokenSource();

        var progress = new CancelAtProgress(cts, 0.5);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ext.RunRenamerKindAsync(
            new RenameRun(
                RenamerFileKind.Video, entities, "op", options, ChunkEntities: 2),
            AllowAll, progress, cts.Token));

        Assert.True(File.Exists(Path.Combine(dir.Root, "Film 0.mkv")));
        Assert.True(File.Exists(Path.Combine(dir.Root, "Film 1.mkv")));
        Assert.True(File.Exists(Path.Combine(dir.Root, "raw 2.mkv")), "the second chunk must not have run");
        Assert.True(File.Exists(Path.Combine(dir.Root, "raw 3.mkv")), "the second chunk must not have run");

        await using var readDb = shared.NewContext();
        var batch = Assert.Single(await readDb.Set<RevertBatchEntity>().AsNoTracking().ToListAsync());
        Assert.Equal("op", batch.OperationId);
        Assert.Equal(2, batch.OriginalCount);
    }

    [Fact]
    public async Task ADestinationTakenByAnEarlierChunk_IsSeenByTheNextOne()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        await using (var seedDb = shared.NewContext())
        {
            var (folderId, _, _) = await ExecutorTestSeed.SeedVideoAsync(seedDb, folderPath, "a.mkv", "Twin");
            var second = new Video { Title = "Twin", Organized = true };
            seedDb.Set<Video>().Add(second);
            await seedDb.SaveChangesAsync();
            await ExecutorTestSeed.SeedAdditionalFileAsync(seedDb, folderId, second.Id, "b.mkv");
        }

        File.WriteAllText(Path.Combine(dir.Root, "a.mkv"), "bytes-a");
        File.WriteAllText(Path.Combine(dir.Root, "b.mkv"), "bytes-b");

        var options = new RenamerOptions { FilenameTemplate = "$title" };
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(shared.NewContext, options);

        await ext.RunRenamerKindAsync(
            new RenameRun(RenamerFileKind.Video, 2, "op", options, ChunkEntities: 1),
            AllowAll, new FakeJobProgress(), default);

        Assert.True(File.Exists(Path.Combine(dir.Root, "Twin.mkv")));
        Assert.True(File.Exists(Path.Combine(dir.Root, "Twin (1).mkv")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "a.mkv")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "b.mkv")));
    }

    [Fact]
    public async Task TwoRowsNamingOneSourcePath_AreRefusedEvenInSeparateChunks()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        string root = dir.Root.Replace('\\', '/');
        Directory.CreateDirectory(Path.Combine(dir.Root, "sub"));
        File.WriteAllText(Path.Combine(dir.Root, "sub", "raw.mkv"), "bytes");

        await using (var seedDb = shared.NewContext())
        {
            // Two rows for one path: one through the folder, one with the subfolder in its basename. The unique index
            // does not see it.
            await ExecutorTestSeed.SeedVideoAsync(seedDb, $"{root}/sub", "raw.mkv", "First");
            await ExecutorTestSeed.SeedVideoAsync(seedDb, root, "sub/raw.mkv", "Second");
        }

        var options = new RenamerOptions { FilenameTemplate = "$title" };
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(shared.NewContext, options);
        var progress = new FakeJobProgress();

        await ext.RunRenamerKindAsync(
            new RenameRun(RenamerFileKind.Video, 2, "op", options, ChunkEntities: 1),
            AllowAll, progress, default);

        Assert.True(File.Exists(Path.Combine(dir.Root, "sub", "raw.mkv")), "a contested source must not move");
        Assert.False(File.Exists(Path.Combine(dir.Root, "sub", "First.mkv")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "sub", "Second.mkv")));

        await using var readDb = shared.NewContext();
        Assert.Empty(await readDb.Set<RevertBatchEntity>().AsNoTracking().ToListAsync());
        Assert.Contains("refused", progress.Reports[^1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AChunkThatDoesNotFit_StopsTheRun_AndLeavesTheEarlierChunkRenamedAndUndoable()
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var dir = new TempDir();
        using var drive = new SecondVolume();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        string keepDir = Path.Combine(dir.Root, "keep");
        string moveDir = Path.Combine(dir.Root, "move");
        Directory.CreateDirectory(keepDir);
        Directory.CreateDirectory(moveDir);
        string keepFwd = keepDir.Replace('\\', '/');
        string moveFwd = moveDir.Replace('\\', '/');
        string destRootFwd = drive.Root.Replace('\\', '/');

        int moveFileId;
        await using (var seedDb = shared.NewContext())
        {
            await ExecutorTestSeed.SeedVideoAsync(seedDb, keepFwd, "raw-keep.mkv", "Kept");
            (_, _, moveFileId) = await ExecutorTestSeed.SeedVideoAsync(seedDb, moveFwd, "raw-move.mkv", "Moved");

            // The guard reads the recorded size, and a seeded row records zero.
            var row = await seedDb.Set<VideoFile>().FirstAsync(f => f.Id == moveFileId);
            row.Size = 4096;
            await seedDb.SaveChangesAsync();
        }

        File.WriteAllText(Path.Combine(keepDir, "raw-keep.mkv"), "bytes");
        File.WriteAllText(Path.Combine(moveDir, "raw-move.mkv"), "bytes");

        var options = new RenamerOptions
        {
            FilenameTemplate = "$title",
            PathDestinations =
            [
                new PathDestinationRule
                {
                    Pattern = moveFwd, Dest = Dest.At(destRootFwd, "Films"), IsRegex = false,
                },
            ],
            FreeSpaceHeadroomBytes = 0,
        };
        var log = new CapturingLogger<Renamer>();
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext, options, [keepFwd, moveFwd, destRootFwd], log: log);
        var progress = new FakeJobProgress();

        string shortVolume = VolumeClassifier.VolumeKey(destRootFwd);
        long Probe(string vol) => vol == shortVolume ? 1L : 1L << 40;

        await ext.RunRenamerKindAsync(
            new RenameRun(RenamerFileKind.Video, 2, "op", options, Probe, ChunkEntities: 1),
            AllowAll, progress, default);

        Assert.True(File.Exists(Path.Combine(keepDir, "Kept.mkv")), "the first chunk must stay renamed");
        Assert.True(File.Exists(Path.Combine(moveDir, "raw-move.mkv")), "a refused chunk must not move");
        Assert.False(File.Exists(Path.Combine(drive.Root, "Films", "Moved.mkv")));

        await using var readDb = shared.NewContext();
        var batch = Assert.Single(await readDb.Set<RevertBatchEntity>().AsNoTracking().ToListAsync());
        Assert.Equal(1, batch.OriginalCount);

        Assert.Equal(1d, progress.LastPercent);
        // An account that may not see paths can still see the message of the job.
        Assert.Contains("insufficient free space", progress.Reports[^1].Message, StringComparison.Ordinal);
        Assert.Contains("1 renamed.", progress.Reports[^1].Message, StringComparison.Ordinal);
        Assert.DoesNotContain(shortVolume, progress.Reports[^1].Message, StringComparison.Ordinal);
        Assert.Contains(log.Entries, e => e.Message.Contains($"{shortVolume}: need", StringComparison.Ordinal));
    }
}
