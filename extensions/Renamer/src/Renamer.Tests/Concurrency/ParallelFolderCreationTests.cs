using Cove.Core.Entities;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Concurrency;

public sealed class ParallelFolderCreationTests
{
    [Fact]
    public async Task ParallelBatch_ManyItemsToSameNewFolder_AllLandInTheOneNewFolder()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        const int k = 12;
        string sourceFolderFwd = dir.Root.Replace('\\', '/');
        string destFolderFwd = sourceFolderFwd + "/sorted";

        IReadOnlyList<int> ids;
        await using (var seedDb = shared.NewContext())
        {
            ids = await ExecutorTestSeed.SeedVideosAsync(
                seedDb, k, i => (sourceFolderFwd, $"raw {i}.mkv", $"Film {i}"));
        }
        for (int i = 0; i < k; i++)
        {
            File.WriteAllText(Path.Combine(dir.Root, $"raw {i}.mkv"), $"bytes-{i}");
        }

        var options = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderTemplate = "sorted",
            PathDestinations =
            [
                new PathDestinationRule
                {
                    Pattern = sourceFolderFwd, Dest = Dest.At(sourceFolderFwd, "sorted"), IsRegex = false,
                },
            ],
        };
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(shared.NewContext, options, [sourceFolderFwd]);
        var progress = new FakeJobProgress();

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, ids, progress, default);

        for (int i = 0; i < k; i++)
        {
            Assert.True(File.Exists(Path.Combine(dir.Root, "sorted", $"Film {i}.mkv")),
                $"Film {i}.mkv missing from the routed folder");
        }
        Assert.Equal(1d, progress.LastPercent);

        await using var verifyDb = shared.NewContext();
        Assert.Equal(1, await verifyDb.Set<Folder>().AsNoTracking().CountAsync(f => f.Path == destFolderFwd));

        await using var journal = new CoveRevertJournal(verifyDb);
        var batch = await JournalPageReader.ReadWholeUndoTargetAsync(journal);
        Assert.NotNull(batch);
        Assert.Equal(k, batch!.Rows.Count);
    }

    // Stands for another rename that saves the same new folder between this one's look and its insert.
    private sealed class OtherRenameWinsTheFolder(SharedCacheSqlite shared) : SaveChangesInterceptor
    {
        public int? Winner { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var added = eventData.Context!.ChangeTracker.Entries<Folder>()
                .FirstOrDefault(e => e.State == EntityState.Added);
            if (Winner is null && added is not null)
            {
                await using var other = shared.NewContext();
                var folder = new Folder { Path = added.Entity.Path, ModTime = DateTime.UtcNow };
                other.Add(folder);
                await other.SaveChangesAsync(cancellationToken);
                Winner = folder.Id;
            }

            return result;
        }
    }

    [Fact]
    public async Task AnAutomaticRenameThatLosesTheRaceForANewFolder_UsesTheFolderThatWon()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        string source = dir.Root.Replace('\\', '/');
        int videoId;
        int fileId;
        await using (var seedDb = shared.NewContext())
        {
            (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(seedDb, source, "raw.mkv", "My Film");
        }
        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");
        var race = new OtherRenameWinsTheFolder(shared);
        var options = new RenamerOptions
        {
            AutoRenamerOnUpdate = true,
            FilenameTemplate = "$title",
            FolderTemplate = "sorted",
            PathDestinations = [new PathDestinationRule { Pattern = source, Dest = Dest.At(source, "sorted") }],
        };
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            () => shared.NewContext(race), options, [source]);

        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));

        Assert.True(File.Exists(Path.Combine(dir.Root, "sorted", "My Film.mkv")));
        await using var verifyDb = shared.NewContext();
        var row = await verifyDb.Set<VideoFile>().AsNoTracking().SingleAsync(f => f.Id == fileId);
        Assert.Equal((race.Winner, source + "/sorted/My Film.mkv"), (row.ParentFolderId, row.Path));
    }

    [Fact]
    public async Task InPlaceRename_StillWorks_NoNewDestinationFolder()
    {
        using var dir = new TempDir();
        await using var shared = await SharedCacheSqlite.CreateAsync();
        string folderFwd = dir.Root.Replace('\\', '/');
        int videoId;
        await using (var seedDb = shared.NewContext())
        {
            (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(seedDb, folderFwd, "raw.mkv", "My Film");
        }
        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");

        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            shared.NewContext, new RenamerOptions { FilenameTemplate = "$title" });
        var progress = new FakeJobProgress();

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], progress, default);

        Assert.True(File.Exists(Path.Combine(dir.Root, "My Film.mkv")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "raw.mkv")));

        await using var verifyDb = shared.NewContext();
        Assert.Equal(1, await verifyDb.Set<Folder>().AsNoTracking().CountAsync());
        Assert.Equal(1d, progress.LastPercent);
    }
}
