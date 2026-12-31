using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Concurrency;

[Collection(SubstDriveScope.CollectionName)]
public sealed class ParallelBatchTests
{
    private static async Task<IReadOnlyList<int>> SeedVideosAsync(
        SharedCacheSqlite shared, TempDir dir, int count, int? skip = null)
    {
        string folderPath = dir.Root.Replace('\\', '/');
        await using var seedDb = shared.NewContext();
        var ids = await ExecutorTestSeed.SeedVideosAsync(
            seedDb, count, i => (folderPath, $"raw {i}.mkv", $"Film {i}"));

        for (int i = 0; i < count; i++)
        {
            if (i != skip)
            {
                File.WriteAllText(Path.Combine(dir.Root, $"raw {i}.mkv"), $"bytes-{i}");
            }
        }

        return ids;
    }

    [Fact]
    public async Task ParallelBatch_AllItemsRenamed_JournalRowsEqualSuccesses()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        const int k = 8;
        var ids = await SeedVideosAsync(shared, dir, k);

        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext, new RenamerOptions { FilenameTemplate = "$title" });
        var progress = new FakeJobProgress();

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, ids, progress, default);

        for (int i = 0; i < k; i++)
        {
            Assert.True(File.Exists(Path.Combine(dir.Root, $"Film {i}.mkv")), $"Film {i}.mkv missing");
            Assert.False(File.Exists(Path.Combine(dir.Root, $"raw {i}.mkv")), $"raw {i}.mkv lingered");
        }

        await using var readDb = shared.NewContext();
        await using var journal = new CoveRevertJournal(readDb);
        var batch = await JournalPageReader.ReadWholeUndoTargetAsync(journal);
        Assert.NotNull(batch);
        Assert.Equal(k, batch!.Rows.Count);
        Assert.Equal(k, batch.Rows.Select(e => e.FileId).Distinct().Count());
        Assert.All(batch.Rows, e =>
        {
            Assert.NotEqual(0, e.FileId);
            Assert.False(string.IsNullOrEmpty(e.OldPath));
        });

        Assert.Equal(1d, progress.LastPercent);
        Assert.Contains(progress.Reports, r => r.Percent is > 0d and <= 0.5d);
        Assert.Contains(progress.Reports, r => r.Percent is > 0.5d and < 1d);
        Assert.All(progress.Reports, r => Assert.InRange(r.Percent, 0d, 1d));
        var seq = progress.Reports.Select(r => r.Percent).ToList();
        Assert.Equal(seq.OrderBy(p => p).ToList(), seq);
    }

    [Fact]
    public async Task ParallelBatch_ItemsThatRenderOneName_AreAllRenamed_NumberedInIdOrder()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        const int k = 8;
        string folderPath = dir.Root.Replace('\\', '/');
        await using var seedDb = shared.NewContext();
        var ids = await ExecutorTestSeed.SeedVideosAsync(
            seedDb, k, i => (folderPath, $"raw {i}.mkv", "Same Film"));
        for (int i = 0; i < k; i++)
        {
            dir.Touch($"raw {i}.mkv", $"bytes-{i}");
        }

        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext, new RenamerOptions { FilenameTemplate = "$title", SameVolumeConcurrency = k });

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, ids, new FakeJobProgress(), default);

        await using var readDb = shared.NewContext();
        for (int i = 0; i < k; i++)
        {
            string expected = i == 0 ? "Same Film.mkv" : $"Same Film ({i}).mkv";
            Assert.Equal($"bytes-{i}", File.ReadAllText(Path.Combine(dir.Root, expected)));
            var row = await readDb.Set<VideoFile>().AsNoTracking().SingleAsync(f => f.VideoId == ids[i]);
            Assert.Equal(expected, row.Basename);
        }
    }

    [Fact]
    public async Task ParallelBatch_NameTakenByAFileCoveDoesNotKnow_AllAreRenamed_NumberedFromThePlainName()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        const int k = 8;
        string folderPath = dir.Root.Replace('\\', '/');
        await using var seedDb = shared.NewContext();
        var ids = await ExecutorTestSeed.SeedVideosAsync(
            seedDb, k, i => (folderPath, $"raw {i}.mkv", "Same Film"));
        for (int i = 0; i < k; i++)
        {
            dir.Touch($"raw {i}.mkv", $"bytes-{i}");
        }
        dir.Touch("Same Film.mkv", "unknown to Cove");

        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext, new RenamerOptions { FilenameTemplate = "$title", SameVolumeConcurrency = k });

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, ids, new FakeJobProgress(), default);

        Assert.Equal("unknown to Cove", File.ReadAllText(Path.Combine(dir.Root, "Same Film.mkv")));
        Assert.Equal(
            Enumerable.Range(0, k).Select(i => $"bytes-{i}"),
            Enumerable.Range(1, k).Select(n => File.ReadAllText(Path.Combine(dir.Root, $"Same Film ({n}).mkv"))).Order());
    }

    [Fact]
    public async Task ParallelBatch_OneItemMissingItsSource_OthersRename_BatchCompletes()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        const int k = 6;
        const int missing = 3;
        var ids = await SeedVideosAsync(shared, dir, k, skip: missing);

        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext, new RenamerOptions { FilenameTemplate = "$title" });
        var progress = new FakeJobProgress();

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, ids, progress, default);

        for (int i = 0; i < k; i++)
        {
            Assert.Equal(i != missing, File.Exists(Path.Combine(dir.Root, $"Film {i}.mkv")));
        }

        await using var readDb = shared.NewContext();
        var missingRow = await readDb.Set<VideoFile>().AsNoTracking()
            .SingleAsync(f => f.VideoId == ids[missing]);
        Assert.Equal($"raw {missing}.mkv", missingRow.Basename);
        Assert.Equal(1d, progress.LastPercent);
    }

    [Fact]
    public async Task SameVolumeBatch_IsExcludedFromTheFreeSpaceRefusal()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        const int k = 5;
        var ids = await SeedVideosAsync(shared, dir, k);

        // One free byte is less than the default headroom, so counting these moves would refuse the batch.
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext, new RenamerOptions { FilenameTemplate = "$title" });
        var progress = new FakeJobProgress();

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, ids, progress, default,
            freeSpaceProbe: _ => 1L);

        for (int i = 0; i < k; i++)
        {
            Assert.True(File.Exists(Path.Combine(dir.Root, $"Film {i}.mkv")), $"Film {i}.mkv missing");
        }
        Assert.Equal(1d, progress.LastPercent);
    }

    [Fact]
    public async Task InFlightFreeSpaceDrop_SkipsCrossVolumeItemGracefully()
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var dir = new TempDir();
        using var drive = new SecondVolume();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        string srcFolder = Path.Combine(dir.Root, "incoming");
        Directory.CreateDirectory(srcFolder);
        string srcPathFwd = srcFolder.Replace('\\', '/');
        string destRootFwd = drive.Root.Replace('\\', '/');

        await using var seedDb = shared.NewContext();
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(seedDb, srcPathFwd, "raw.mkv", "My Film");
        File.WriteAllText(Path.Combine(srcFolder, "raw.mkv"), "bytes");

        // The guard reads the recorded size, and a seeded row records zero.
        var fileRow = await seedDb.Set<VideoFile>().FirstAsync(f => f.Id == fileId);
        fileRow.Size = 4096;
        await seedDb.SaveChangesAsync();

        var options = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderTemplate = "Films",
            PathDestinations =
            [
                new PathDestinationRule
                {
                    Pattern = srcPathFwd, Dest = Dest.At(destRootFwd, "Films"), IsRegex = false,
                },
            ],
            FreeSpaceHeadroomBytes = 0,
        };
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext, options, [srcPathFwd, destRootFwd]);

        // Room at the first check, none at the one just before the copy.
        int calls = 0;
        long Probe(string vol) => Interlocked.Increment(ref calls) == 1 ? 1L << 40 : 1L;

        var progress = new FakeJobProgress();
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], progress, default, Probe);

        Assert.Equal(2, calls);
        Assert.True(File.Exists(Path.Combine(srcFolder, "raw.mkv")),
            "the source must stay put when the in-flight free-space check skips the move");
        Assert.False(File.Exists(Path.Combine(drive.Root, "Films", "My Film.mkv")),
            "no file must land on the destination after an in-flight free-space skip");
        Assert.Equal(1d, progress.LastPercent);
    }

    [Fact]
    public async Task ACopyToAnotherVolume_RaisesTheProgressBeforeTheFileIsDone()
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var dir = new TempDir();
        using var drive = new SecondVolume();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        string source = dir.Root.Replace('\\', '/');
        string target = drive.Root.Replace('\\', '/');
        const int size = 20 << 20;

        await using var seedDb = shared.NewContext();
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(seedDb, source, "raw.mkv", "My Film", size: size);
        await File.WriteAllBytesAsync(Path.Combine(dir.Root, "raw.mkv"), new byte[size]);

        var options = new RenamerOptions
        {
            FilenameTemplate = "$title",
            PathDestinations =
            [
                new PathDestinationRule { Pattern = source, Dest = Dest.At(target, "Films"), IsRegex = false },
            ],
            FreeSpaceHeadroomBytes = 0,
        };
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext, options, [source, target]);

        var progress = new FakeJobProgress();
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], progress, default);

        Assert.True(File.Exists(Path.Combine(drive.Root, "Films", "My Film.mkv")));
        Assert.True(
            progress.Reports.Count(r => r.Percent is > 0.05d and < 0.85d) >= 10,
            string.Join(", ", progress.Reports.Select(r => r.Percent)));
    }

    // Cove's RunBatchAsync takes one limit for a whole list. A copy between volumes is limited for each pair
    // of volumes, because the limit protects a disk. The free-space probe runs once for each copy, so it
    // counts the copies in flight.
    [Fact]
    public async Task CrossVolumeCopies_RunNoMoreThanTheConfiguredPerPairConcurrency()
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        const int files = 6;
        const int allowed = 2;

        using var dir = new TempDir();
        using var drive = new SecondVolume();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        string srcPathFwd = dir.Root.Replace('\\', '/');
        string destRootFwd = drive.Root.Replace('\\', '/');
        var ids = await SeedVideosAsync(shared, dir, files);

        var options = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderTemplate = "Films",
            CrossVolumeConcurrency = allowed,
            FreeSpaceHeadroomBytes = 0,
            PathDestinations =
            [
                new PathDestinationRule
                {
                    Pattern = srcPathFwd, Dest = Dest.At(destRootFwd, "Films"), IsRegex = false,
                },
            ],
        };
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext, options, [srcPathFwd, destRootFwd]);

        // Holds the copies until the allowed number run together, so the overlap does not depend on the
        // scheduler.
        using var rendezvous = new Barrier(allowed);
        int calls = 0;
        int live = 0;
        int peak = 0;

        long Probe(string volume)
        {
            // The first call is the check for the whole batch, before any copy starts.
            if (Interlocked.Increment(ref calls) == 1)
            {
                return 1L << 40;
            }

            InterlockedMax(ref peak, Interlocked.Increment(ref live));
            rendezvous.SignalAndWait(TimeSpan.FromSeconds(30));
            Interlocked.Decrement(ref live);
            return 1L << 40;
        }

        await ext.RunRenamerBatchAsync(
            RenamerFileKind.Video, [.. ids], new FakeJobProgress(), default, Probe);

        Assert.True(
            peak <= allowed,
            $"{peak} cross-volume copies were in flight at once, with {allowed} configured over "
                + $"{files} files - the per-pair bound is not holding");
        Assert.Equal(allowed, peak);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen = Volatile.Read(ref target);
        while (value > seen)
        {
            int actual = Interlocked.CompareExchange(ref target, value, seen);
            if (actual == seen)
            {
                return;
            }

            seen = actual;
        }
    }
}
