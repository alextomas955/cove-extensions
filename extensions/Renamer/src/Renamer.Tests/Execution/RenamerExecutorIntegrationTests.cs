using Cove.Core.Entities;
using Cove.Core.Events;
using Cove.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution;

[Collection(SubstDriveScope.CollectionName)]
public sealed class RenamerExecutorIntegrationTests
{
    [Fact]
    public async Task MovesDiskAndUpdatesRecord_RecomputedPathMatches_PublishesEvent()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw clip.mkv", "My Film");

        string oldFull = Path.Combine(dir.Root, "raw clip.mkv");
        File.WriteAllText(oldFull, "video-bytes");

        var port = new CoveRenamerDataPort(db);
        var bus = new CapturingEventBus();
        var journal = new CoveRevertJournal(db);

        bool crossTouched = false;
        var recordingCross = new CrossVolumeMover((_, _) =>
        {
            crossTouched = true;
            return Task.CompletedTask;
        });
        var executor = new RenamerExecutor(port, bus, journal, "run-test", recordingCross);

        var options = new RenamerOptions { FilenameTemplate = "$title" };

        var plan = await new RenamerPlanner(port).PlanAsync(RenamerFileKind.Video, videoId, options, default);
        var result = await executor.ExecuteAsync(plan, options);

        string newFull = Path.Combine(dir.Root, "My Film.mkv");
        Assert.True(File.Exists(newFull), "renamed file must exist on disk");
        Assert.False(File.Exists(oldFull), "old file must be gone");
        Assert.Equal("video-bytes", File.ReadAllText(newFull));

        var (basename, path) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal("My Film.mkv", basename);
        Assert.Equal(folderPath + "/My Film.mkv", path);

        var renamedItem = Assert.Single(result.Renamed);
        Assert.Equal(RenamerStatus.Rename, renamedItem.Status);
        Assert.Empty(result.Failed);
        Assert.Empty(result.Skipped);
        var revert = Assert.Single(await JournalPageReader.ReadAllRowsAsync(journal, "run-test"));
        Assert.Equal(fileId, revert.FileId);
        Assert.Equal(folderPath + "/raw clip.mkv", revert.OldPath);

        var evt = Assert.IsType<EntityEvent>(Assert.Single(bus.Published));
        Assert.Equal(EventType.VideoUpdated, evt.Type);
        Assert.Equal("Video", evt.EntityType);
        Assert.Equal(videoId, evt.EntityId);

        Assert.False(crossTouched, "an in-folder rename must not take the cross-volume copy path");
    }

    [Fact]
    public async Task SaveCancelled_RollsBackAndPropagates_NeverFailed()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, _) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw clip.mkv", "My Film");

        string oldFull = Path.Combine(dir.Root, "raw clip.mkv");
        File.WriteAllText(oldFull, "video-bytes");

        var options = new RenamerOptions { FilenameTemplate = "$title" };
        var plan = await new RenamerPlanner(new CoveRenamerDataPort(db))
            .PlanAsync(RenamerFileKind.Video, videoId, options, default);

        var executor = new RenamerExecutor(
            new CancelOnSaveDataPort(db), new CapturingEventBus(), new CoveRevertJournal(db), "run-test");

        await Assert.ThrowsAsync<OperationCanceledException>(() => executor.ExecuteAsync(plan, options));

        string newFull = Path.Combine(dir.Root, "My Film.mkv");
        Assert.True(File.Exists(oldFull), "cancel rollback must restore the source");
        Assert.False(File.Exists(newFull), "no file may linger at the new path after a cancelled save");
        Assert.Equal("video-bytes", File.ReadAllText(oldFull));
    }

    [Fact]
    public async Task MissingSource_ClassifiedSkipMissingSource_NotSkipLocked()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, _) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "gone.mkv", "My Film");

        var port = new CoveRenamerDataPort(db);
        var bus = new CapturingEventBus();
        var journal = new CoveRevertJournal(db);
        var executor = new RenamerExecutor(port, bus, journal, "run-test");

        var options = new RenamerOptions { FilenameTemplate = "$title" };

        var plan = await new RenamerPlanner(port).PlanAsync(RenamerFileKind.Video, videoId, options, default);
        var result = await executor.ExecuteAsync(plan, options);

        var skippedItem = Assert.Single(result.Skipped);
        Assert.Equal(RenamerStatus.SkipMissingSource, skippedItem.Status);
        Assert.Contains("missing", skippedItem.Reason);

        Assert.Empty(result.Renamed);
        Assert.Empty(result.Failed);
        Assert.Empty(await JournalPageReader.ReadAllRowsAsync(journal, "run-test"));
        Assert.Empty(bus.Published);
    }

    // A program that has the old file open keeps it on disk after a move to another drive.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFileThatAnotherRenameTookSinceThePlan_IsLeftAlone_ThoughItsOldCopyIsStillThere(
        bool whileAnotherFileOfTheItemMoved)
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (folderId, videoId, firstId) = await ExecutorTestSeed.SeedVideoAsync(
            db, dir.Root.Replace('\\', '/'), "first.avi", "Old");
        int fileId = await ExecutorTestSeed.SeedAdditionalFileAsync(db, folderId, videoId, "raw.mkv");
        dir.Touch("first.avi", "bytes");
        dir.Touch("raw.mkv", "bytes");
        var port = new CoveRenamerDataPort(db);
        var bus = new CapturingEventBus();
        var options = new RenamerOptions { FilenameTemplate = "$title" };
        var plan = await new RenamerPlanner(port).PlanAsync(RenamerFileKind.Video, videoId, options, default);
        dir.Touch("New.mkv", "bytes");
        void AnotherRenameTakesIt()
        {
            db.Set<VideoFile>().Where(f => f.Id == fileId)
                .ExecuteUpdate(f => f.SetProperty(x => x.Basename, "New.mkv"));
            db.ChangeTracker.Clear();
        }

        if (whileAnotherFileOfTheItemMoved)
        {
            bus.OnPublish = AnotherRenameTakesIt;
        }
        else
        {
            AnotherRenameTakesIt();
        }

        var result = await new RenamerExecutor(port, bus, new CoveRevertJournal(db), "run-test")
            .ExecuteAsync(plan, options);

        Assert.Equal(firstId, Assert.Single(result.Renamed).FileId);
        Assert.Equal(RenamerStatus.NoOp, Assert.Single(result.Skipped).Status);
        Assert.Equal(
            ["New.mkv", "Old.avi", "raw.mkv"],
            Directory.GetFiles(dir.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("New.mkv", (await ExecutorTestSeed.ReadFileAsync(db, fileId)).basename);
    }

    [Fact]
    public async Task AFileGivenToAnotherItemWhileARunIsBusy_KeepsItsNameAndItsPlace()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (folderId, videoId, firstId) = await ExecutorTestSeed.SeedVideoAsync(
            db, dir.Root.Replace('\\', '/'), "first.avi", "Old");
        int fileId = await ExecutorTestSeed.SeedAdditionalFileAsync(db, folderId, videoId, "raw.mkv");
        var other = new Video { Title = "Other" };
        db.Set<Video>().Add(other);
        await db.SaveChangesAsync();
        dir.Touch("first.avi", "bytes");
        dir.Touch("raw.mkv", "bytes");
        var port = new CoveRenamerDataPort(db);
        var bus = new CapturingEventBus
        {
            OnPublish = () => db.Set<VideoFile>().Where(f => f.Id == fileId)
                .ExecuteUpdate(f => f.SetProperty(x => x.VideoId, other.Id)),
        };
        var options = new RenamerOptions { FilenameTemplate = "$title" };
        var plan = await new RenamerPlanner(port).PlanAsync(RenamerFileKind.Video, videoId, options, default);

        var result = await new RenamerExecutor(port, bus, new CoveRevertJournal(db), "run-test")
            .ExecuteAsync(plan, options);

        Assert.Equal(firstId, Assert.Single(result.Renamed).FileId);
        Assert.Equal(RenamerStatus.NoOp, Assert.Single(result.Skipped).Status);
        Assert.Equal(
            ["Old.avi", "raw.mkv"],
            Directory.GetFiles(dir.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("raw.mkv", (await ExecutorTestSeed.ReadFileAsync(db, fileId)).basename);
    }

    // A drive can go away between the plan and the move.
    [Fact]
    public async Task ALibraryFolderThatIsGoneAfterThePlan_IsNotCreatedByTheMove()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string source = Directory.CreateDirectory(Path.Combine(dir.Root, "source")).FullName.Replace('\\', '/');
        string archive = Directory.CreateDirectory(Path.Combine(dir.Root, "archive")).FullName.Replace('\\', '/');
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(db, source, "raw clip.mkv", "My Film");
        File.WriteAllText(Path.Combine(source, "raw clip.mkv"), "video-bytes");
        var port = new CoveRenamerDataPort(db, new CoveConfiguration
        {
            CovePaths = [new CovePath { Path = source }, new CovePath { Path = archive }],
        });
        var options = new RenamerOptions { FilenameTemplate = "$title", FolderRoot = archive, FolderTemplate = "films" };
        var plan = await new RenamerPlanner(port).PlanAsync(RenamerFileKind.Video, videoId, options, default);
        Assert.Equal(RenamerStatus.Move, Assert.Single(plan.Items).Status);
        Directory.Delete(archive);

        var executor = new RenamerExecutor(port, new CapturingEventBus(), new CoveRevertJournal(db), "run-test");
        var result = await executor.ExecuteAsync(plan, options);

        Assert.Equal(RenamerStatus.SkipRootMissing, Assert.Single(result.Skipped).Status);
        Assert.False(Directory.Exists(archive));
        Assert.True(File.Exists(Path.Combine(source, "raw clip.mkv")));
    }

    [Fact]
    public async Task CrossVolumeBranch_HappyMove_UsesCrossMover_DiskAndDbUpdated()
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var src = new TempDir();
        using var dst = new SecondVolume();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string srcFolder = src.Root.Replace('\\', '/');
        string dstFolder = dst.Root.Replace('\\', '/').TrimEnd('/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, srcFolder, "clip.mkv", "My Film");

        string oldFull = Path.Combine(src.Root, "clip.mkv");
        File.WriteAllText(oldFull, "cross-bytes");

        string newFull = dstFolder + "/My Film.mkv";
        Assert.False(VolumeClassifier.SameVolume(srcFolder + "/clip.mkv", newFull),
            "precondition: subst destination must be a different path root than the temp source");

        var port = new CoveRenamerDataPort(db);
        var bus = new CapturingEventBus();
        var journal = new CoveRevertJournal(db);
        var executor = new RenamerExecutor(port, bus, journal, "run-test", new CrossVolumeMover());

        var plan = new RenamerPlan(videoId, RenamerFileKind.Video,
        [
            new RenamerPlanItem(fileId, srcFolder + "/clip.mkv", newFull,
                RenamerStatus.Move, "My Film.mkv", dstFolder),
        ]);

        var result = await executor.ExecuteAsync(plan, new RenamerOptions());

        string newOnDisk = Path.Combine(dst.Root, "My Film.mkv");
        Assert.True(File.Exists(newOnDisk), "cross-moved file must exist at the dest root");
        Assert.Equal("cross-bytes", File.ReadAllText(newOnDisk));
        Assert.False(File.Exists(oldFull), "source must be deleted (delete-source-last) after a verified cross move");
        Assert.Equal([newOnDisk], Directory.GetFileSystemEntries(dst.Root));

        var movedItem = Assert.Single(result.Renamed);
        Assert.Equal(RenamerStatus.Move, movedItem.Status);
        Assert.Empty(result.Failed);
        Assert.Empty(result.Skipped);
        Assert.Single(await JournalPageReader.ReadAllRowsAsync(journal, "run-test"));

        var (basename, path) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal("My Film.mkv", basename);
        Assert.Equal(dstFolder + "/My Film.mkv", path);

        var evt = Assert.IsType<EntityEvent>(Assert.Single(bus.Published));
        Assert.Equal(EventType.VideoUpdated, evt.Type);
        Assert.Equal(videoId, evt.EntityId);
    }

    [Fact]
    public async Task CrossVolumeSaveFailure_RollsBackThroughCrossMover_SourceRestored()
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var src = new TempDir();
        using var dst = new SecondVolume();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string srcFolder = src.Root.Replace('\\', '/');
        string dstFolder = dst.Root.Replace('\\', '/').TrimEnd('/');

        var (_, videoId, fileA) =
            await ExecutorTestSeed.SeedVideoAsync(db, srcFolder, "a.mkv", "Film A");

        // Another row holds this name, so the save breaks the unique index after the move.
        var destFolder = new Folder { Path = dstFolder, ModTime = DateTime.UtcNow };
        db.Set<Folder>().Add(destFolder);
        await db.SaveChangesAsync();
        await ExecutorTestSeed.SeedAdditionalFileAsync(db, destFolder.Id, videoId, "taken.mkv");

        string oldA = Path.Combine(src.Root, "a.mkv");
        File.WriteAllText(oldA, "A-bytes");
        string newOnDisk = Path.Combine(dst.Root, "taken.mkv");
        Assert.False(File.Exists(newOnDisk), "precondition: dest free so the CROSS move happens before the save");

        string newFull = dstFolder + "/taken.mkv";
        Assert.False(VolumeClassifier.SameVolume(srcFolder + "/a.mkv", newFull),
            "precondition: cross-volume pair");

        var plan = new RenamerPlan(videoId, RenamerFileKind.Video,
        [
            new RenamerPlanItem(fileA, srcFolder + "/a.mkv", newFull,
                RenamerStatus.Move, "taken.mkv", dstFolder),
        ]);

        var journal = new CoveRevertJournal(db);
        var executor = new RenamerExecutor(
            new CollisionBlindDataPort(db), new CapturingEventBus(), journal, "run-test",
            new CrossVolumeMover());

        var result = await executor.ExecuteAsync(plan, new RenamerOptions());

        var failedItem = Assert.Single(result.Failed);
        Assert.Equal(RenamerStatus.Failed, failedItem.Status);
        Assert.Contains("rolled back", failedItem.Reason);
        Assert.Empty(result.Renamed);
        Assert.Empty(await JournalPageReader.ReadAllRowsAsync(journal, "run-test"));

        Assert.True(File.Exists(oldA), "cross rollback must copy the file back to its old path");
        Assert.Equal("A-bytes", File.ReadAllText(oldA));
        Assert.False(File.Exists(newOnDisk), "rolled-back file must not linger at the dest");
        Assert.DoesNotContain(Directory.GetFileSystemEntries(dst.Root), e => e.Contains(".rnm", StringComparison.Ordinal));

        var (basenameA, pathA) = await ExecutorTestSeed.ReadFileAsync(db, fileA);
        Assert.Equal("a.mkv", basenameA);
        Assert.Equal(srcFolder + "/a.mkv", pathA);
    }

    [Fact]
    public async Task CrossVolumeSaveFailure_RollbackWarnings_Surfaced_NotSilentlyRolledBack()
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var src = new TempDir();
        using var dst = new SecondVolume();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string srcFolder = src.Root.Replace('\\', '/');
        string dstFolder = dst.Root.Replace('\\', '/').TrimEnd('/');

        var (_, videoId, fileA) =
            await ExecutorTestSeed.SeedVideoAsync(db, srcFolder, "a.mkv", "Film A");

        string oldA = Path.Combine(src.Root, "a.mkv");
        File.WriteAllText(oldA, "A-bytes");

        string newFull = dstFolder + "/My Film.mkv";
        Assert.False(VolumeClassifier.SameVolume(srcFolder + "/a.mkv", newFull),
            "precondition: cross-volume pair");

        var plan = new RenamerPlan(videoId, RenamerFileKind.Video,
        [
            new RenamerPlanItem(fileA, srcFolder + "/a.mkv", newFull,
                RenamerStatus.Move, "My Film.mkv", dstFolder),
        ]);

        // Takes the old name before the save fails, so the rollback cannot put the file back.
        var port = new ReoccupyOldSlotThenThrowDataPort(db, oldA);
        var executor = new RenamerExecutor(
            port, new CapturingEventBus(), new CoveRevertJournal(db), "run-test",
            new CrossVolumeMover());

        var result = await executor.ExecuteAsync(plan, new RenamerOptions());

        var failedItem = Assert.Single(result.Failed);
        Assert.Equal(RenamerStatus.Failed, failedItem.Status);
        Assert.Contains("rollback INCOMPLETE", failedItem.Reason);
        Assert.Contains("rollback target re-occupied", failedItem.Reason);
        Assert.DoesNotContain("file rolled back", failedItem.Reason);
        Assert.Empty(result.Renamed);

        string newOnDisk = Path.Combine(dst.Root, "My Film.mkv");
        Assert.True(File.Exists(newOnDisk), "the moved file must survive a rollback that could not complete");
        Assert.Equal("A-bytes", File.ReadAllText(newOnDisk));
        Assert.Equal("intruder bytes re-occupying the old slot", File.ReadAllText(oldA));
    }

    [Fact]
    public async Task DerivedTitle_ReachesTheDatabase_OnlyOnAnItemThatHadNone_AndTheRenameSettles()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        string siblingDir = Path.Combine(dir.Root, "sibling");
        Directory.CreateDirectory(siblingDir);

        var date = new DateOnly(2021, 3, 14);
        var (_, titlelessId, _) = await ExecutorTestSeed.SeedVideoAsync(
            db, folderPath, "raw clip.mkv", title: null!, date: date, height: 2160, width: 3840);
        var (_, titledId, _) = await ExecutorTestSeed.SeedVideoAsync(
            db, siblingDir.Replace('\\', '/'), "other raw.mkv", "Kept Title", date: date,
            height: 2160, width: 3840);
        File.WriteAllText(Path.Combine(dir.Root, "raw clip.mkv"), "a");
        File.WriteAllText(Path.Combine(siblingDir, "other raw.mkv"), "b");

        // With "$title" alone the derived title equals the stem, and nothing would act.
        var options = new RenamerOptions
        {
            FilenameTemplate = "{$date - }$title{ [$resolution]}",
            FilenameAsTitle = true,
        };

        var port = new CoveRenamerDataPort(db);
        var planner = new RenamerPlanner(port);
        var executor = new RenamerExecutor(
            port, new CapturingEventBus(), new CoveRevertJournal(db), "run-test");

        foreach (int id in new[] { titlelessId, titledId })
        {
            var plan = await planner.PlanAsync(RenamerFileKind.Video, id, options, default);
            var run = await executor.ExecuteAsync(plan, options);
            Assert.Empty(run.Failed);
            Assert.Single(run.Renamed);
        }

        // Written out, never computed from the engine.
        Assert.True(
            File.Exists(Path.Combine(dir.Root, "2021-03-14 - raw clip [4K].mkv")),
            "the title-less item was not renamed to the name its derived title produces");

        Assert.Equal("raw clip", await ExecutorTestSeed.ReadVideoTitleAsync(db, titlelessId));
        Assert.Equal("Kept Title", await ExecutorTestSeed.ReadVideoTitleAsync(db, titledId));

        var second = await planner.PlanAsync(RenamerFileKind.Video, titlelessId, options, default);
        Assert.All(second.Items, i => Assert.Equal(RenamerStatus.NoOp, i.Status));
    }

    [Fact]
    public async Task DerivedTitle_IsNotRecorded_WhenTheRenameSaveFails()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (folderId, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(
            db, folderPath, "raw clip.mkv", title: null!);

        // A row with no file, so the check on disk passes and the save refuses.
        await ExecutorTestSeed.SeedAdditionalFileAsync(db, folderId, videoId, "taken.mkv");

        string oldFull = Path.Combine(dir.Root, "raw clip.mkv");
        File.WriteAllText(oldFull, "video-bytes");

        var plan = new RenamerPlan(videoId, RenamerFileKind.Video,
        [
            new RenamerPlanItem(
                fileId, folderPath + "/raw clip.mkv", folderPath + "/taken.mkv",
                RenamerStatus.Rename, "taken.mkv", folderPath, DerivedTitle: "raw clip"),
        ]);

        var executor = new RenamerExecutor(
            new CollisionBlindDataPort(db), new CapturingEventBus(), new CoveRevertJournal(db),
            "run-test");

        var result = await executor.ExecuteAsync(plan, new RenamerOptions());

        var failedItem = Assert.Single(result.Failed);
        Assert.Contains("rolled back", failedItem.Reason);
        Assert.True(File.Exists(oldFull), "the rollback must restore the source");

        Assert.True(
            string.IsNullOrEmpty(await ExecutorTestSeed.ReadVideoTitleAsync(db, videoId)),
            "a title was recorded for a rename that never committed");
    }

    private sealed class ReoccupyOldSlotThenThrowDataPort(DbContext db, string oldSlot)
        : CoveRenamerDataPort(db)
    {
        public override Task<string> ApplyAndSaveAsync(
            RenamerFileMutation mutation, CancellationToken ct = default)
        {
            File.WriteAllText(oldSlot, "intruder bytes re-occupying the old slot");
            throw new InvalidOperationException("forced save failure");
        }
    }
}
