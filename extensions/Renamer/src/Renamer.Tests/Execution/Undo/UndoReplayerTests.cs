using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Events;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution.Undo;

public sealed class UndoReplayerTests
{
    private const string RunId = "run-test";

    [Fact]
    public async Task MultiEntityBatch_PublishesTwoCorrectEntityIds()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        // Keeps the video ids apart from the file ids. The events must carry the video ids.
        await ExecutorTestSeed.SeedDecoyVideoAsync(db);
        var (folderId, video1, file1) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "one.mkv", "First");
        // In the same folder, because Folder.Path is unique.
        var (video2, file2) = await SeedSecondVideoInFolderAsync(db, folderId, "two.mkv", "Second");
        Assert.NotEqual(video1, file1);
        Assert.NotEqual(video2, file2);

        File.WriteAllText(Path.Combine(dir.Root, "one.mkv"), "1");
        File.WriteAllText(Path.Combine(dir.Root, "two.mkv"), "2");

        var port = new CoveRenamerDataPort(db);
        var batch = await RenameIntoOneBatchAsync(db, port, video1, video2);

        Assert.Equal(2, batch.Rows.Count);

        var undoBus = new CapturingEventBus();
        var result = await new UndoReplayer(port, undoBus).RevertAsync(batch);

        Assert.Equal(2, result.Undone);
        var ids = undoBus.Published.Cast<EntityEvent>().Select(e => e.EntityId).ToHashSet();
        Assert.Equal(new[] { video1, video2 }.ToHashSet(), ids);
    }

    [Fact]
    public async Task AnOccupiedOldSlot_WhoseFolderHasNoRow_IsSkipped_WithoutCreatingOne()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (folderId, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "one.mkv", "First");
        File.WriteAllText(Path.Combine(dir.Root, "one.mkv"), "1");

        var port = new CoveRenamerDataPort(db);
        var batch = await RenameIntoOneBatchAsync(db, port, videoId);

        // The original folder now exists on disk only.
        var folder = await db.Set<Folder>().SingleAsync(f => f.Id == folderId);
        folder.Path = folderPath + "-elsewhere";
        await db.SaveChangesAsync();
        File.WriteAllText(Path.Combine(dir.Root, "one.mkv"), "squatter");

        var result = await new UndoReplayer(port, new CapturingEventBus()).RevertAsync(batch);

        Assert.Equal(UndoStopReason.OriginalLocationOccupied, Assert.Single(result.Skipped).Stop);
        Assert.False(await db.Set<Folder>().AnyAsync(f => f.Path == folderPath));
    }

    [Fact]
    public async Task PartialFailure_PreoccupiedOldSlot_SkippedNotClobbered_OthersRestored()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (folderId, video1, _) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "one.mkv", "First");
        var (video2, _) = await SeedSecondVideoInFolderAsync(db, folderId, "two.mkv", "Second");

        File.WriteAllText(Path.Combine(dir.Root, "one.mkv"), "1");
        File.WriteAllText(Path.Combine(dir.Root, "two.mkv"), "2");

        var port = new CoveRenamerDataPort(db);
        var batch = await RenameIntoOneBatchAsync(db, port, video1, video2);

        File.WriteAllText(Path.Combine(dir.Root, "one.mkv"), "squatter");

        var undoBus = new CapturingEventBus();
        var result = await new UndoReplayer(port, undoBus).RevertAsync(batch);

        Assert.Equal(1, result.Undone);
        Assert.Empty(result.Failed);
        var skipped = Assert.Single(result.Skipped);
        Assert.Equal(UndoStopReason.OriginalLocationOccupied, skipped.Stop);
        Assert.EndsWith("/one.mkv", skipped.OldPath);

        Assert.Equal("squatter", File.ReadAllText(Path.Combine(dir.Root, "one.mkv")));
        Assert.True(File.Exists(Path.Combine(dir.Root, "First.mkv")), "video1 left at NEW, not clobbered");

        Assert.True(File.Exists(Path.Combine(dir.Root, "two.mkv")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "Second.mkv")));
    }

    [Fact]
    public async Task ARestoredFile_WhoseEventCannotBePublished_CountsAsRestored_WithAWarning()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw.mkv", "My Film");
        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");
        var port = new CoveRenamerDataPort(db);
        var batch = await RenameIntoOneBatchAsync(db, port, videoId);

        var bus = new CapturingEventBus { PublishThrow = new InvalidOperationException("no listener") };
        var result = await new UndoReplayer(port, bus).RevertAsync(batch);

        Assert.Equal(1, result.Undone);
        Assert.Empty(result.Failed);
        Assert.Contains("no listener", Assert.Single(result.Warnings).Detail);
        Assert.True(File.Exists(Path.Combine(dir.Root, "raw.mkv")));
        Assert.Equal("raw.mkv", (await ExecutorTestSeed.ReadFileAsync(db, fileId)).basename);
    }

    [Fact]
    public async Task SaveThrow_RollsDiskBackToNew_ReportsFailed()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, _) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw.mkv", "My Film");

        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");

        var port = new CoveRenamerDataPort(db);
        var batch = await RenameIntoOneBatchAsync(db, port, videoId);

        string newFull = Path.Combine(dir.Root, "My Film.mkv");
        Assert.True(File.Exists(newFull));


        var throwingPort = new ThrowOnSaveDataPort(db);
        var undoBus = new CapturingEventBus();
        var result = await new UndoReplayer(throwingPort, undoBus).RevertAsync(batch);

        Assert.Equal(0, result.Undone);
        Assert.Single(result.Failed);
        Assert.Empty(undoBus.Published);

        Assert.True(File.Exists(newFull), "disk rolled back to new on save throw");
        Assert.False(File.Exists(Path.Combine(dir.Root, "raw.mkv")), "old slot must not hold the file after rollback");
    }

    [Fact]
    public async Task ASaveTheDatabaseRefused_IsNotSentAgainByTheNextEntry()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (folderId, video1, file1) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "one.mkv", "First");
        var (video2, file2) = await SeedSecondVideoInFolderAsync(db, folderId, "two.mkv", "Second");
        File.WriteAllText(Path.Combine(dir.Root, "one.mkv"), "1");
        File.WriteAllText(Path.Combine(dir.Root, "two.mkv"), "2");

        var batch = await RenameIntoOneBatchAsync(db, new CoveRenamerDataPort(db), video1, video2);

        // Its save breaks the unique index after the move. The newest row is undone first, so the first file comes
        // after it.
        await ExecutorTestSeed.SeedAdditionalFileAsync(db, folderId, video1, "two.mkv");

        var result = await new UndoReplayer(new CollisionBlindDataPort(db), new CapturingEventBus())
            .RevertAsync(batch);

        Assert.Equal(file2, Assert.Single(result.Failed).FileId);
        Assert.Equal(file1, Assert.Single(result.Restored).FileId);
        Assert.True(File.Exists(Path.Combine(dir.Root, "one.mkv")));
        Assert.True(File.Exists(Path.Combine(dir.Root, "Second.mkv")));
        Assert.Equal("one.mkv", (await ExecutorTestSeed.ReadFileAsync(db, file1)).basename);
        Assert.Equal("Second.mkv", (await ExecutorTestSeed.ReadFileAsync(db, file2)).basename);
    }

    [Fact]
    public async Task AFileAlreadyBackAtItsOldPath_CountsAsRestored()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw.mkv", "My Film");
        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");
        var port = new CoveRenamerDataPort(db);
        var batch = await RenameIntoOneBatchAsync(db, port, videoId);

        Assert.Equal(1, (await new UndoReplayer(port, new CapturingEventBus()).RevertAsync(batch)).Undone);
        var again = await new UndoReplayer(port, new CapturingEventBus()).RevertAsync(batch);

        Assert.Equal(batch.Rows, again.Restored);
        Assert.Empty(again.Skipped);
        Assert.True(File.Exists(Path.Combine(dir.Root, "raw.mkv")));
    }

    [Fact]
    public async Task AFileRenamedTwiceInOneBatch_IsTakenBackThroughBothNames()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "a.mkv", "Film A");
        File.WriteAllText(Path.Combine(dir.Root, "a.mkv"), "bytes");

        // The oldest row's name is taken until the newest row is undone.
        var batch = new RevertBatch(RunId, RenamerFileKind.Video,
        [
            new RevertRow(RunId, Seq: 2, videoId, fileId, folderPath + "/b.mkv", SidecarsJson: ""),
            new RevertRow(RunId, Seq: 1, videoId, fileId, folderPath + "/a.mkv", SidecarsJson: ""),
        ]);

        var result = await new UndoReplayer(new CoveRenamerDataPort(db), new CapturingEventBus())
            .RevertAsync(batch);

        Assert.Equal(2, result.Undone);
        Assert.True(File.Exists(Path.Combine(dir.Root, "a.mkv")));
        Assert.Equal("a.mkv", (await ExecutorTestSeed.ReadFileAsync(db, fileId)).basename);
    }

    [Fact]
    public async Task SameVolume_DoesNotInvokeCrossMover()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, _) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw clip.mkv", "My Film");

        string oldFull = Path.Combine(dir.Root, "raw clip.mkv");
        File.WriteAllText(oldFull, "video-bytes");

        var port = new CoveRenamerDataPort(db);
        var batch = await RenameIntoOneBatchAsync(db, port, videoId);

        string newFull = Path.Combine(dir.Root, "My Film.mkv");
        Assert.True(VolumeClassifier.SameVolume(newFull, oldFull),
            "precondition: an in-place renamer under one root is same-volume");

        // Its seam runs only if the cross-volume copy does.
        bool crossTouched = false;
        var recordingCross = new CrossVolumeMover((_, _) =>
        {
            crossTouched = true;
            return Task.CompletedTask;
        });

        var undoBus = new CapturingEventBus();
        var result = await new UndoReplayer(port, undoBus, cross: recordingCross)
            .RevertAsync(batch);

        Assert.Equal(1, result.Undone);
        Assert.Empty(result.Failed);
        Assert.Empty(result.Skipped);
        Assert.False(crossTouched, "a same-volume undo must NOT invoke the CrossVolumeMover");

        Assert.True(File.Exists(oldFull));
        Assert.False(File.Exists(newFull));
        Assert.Equal("video-bytes", File.ReadAllText(oldFull));
    }

    [Fact]
    public async Task UndoSaveCommitsToAPathTheFileIsNotAt_DiskAndRowBothGoBackToTheRenamedPath()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileA) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "a.mkv", "Film A");
        File.WriteAllText(Path.Combine(dir.Root, "a.mkv"), "A-bytes");

        var journal = new CoveRevertJournal(db);
        await journal.BeginBatchAsync("run-test", "run-test", RenamerFileKind.Video, DateTime.UtcNow);
        await RenameAToBAsync(db, journal, videoId, fileA, folderPath);

        string renamed = Path.Combine(dir.Root, "b.mkv");
        Assert.True(File.Exists(renamed), "precondition: the forward rename must have happened");

        var batch = await JournalPageReader.ReadWholeUndoTargetAsync(journal);
        Assert.NotNull(batch);
        var result = await new UndoReplayer(new MisreportingSaveDataPort(db), new CapturingEventBus())
            .RevertAsync(batch);

        var failure = Assert.Single(result.Failed);
        Assert.Equal(UndoStopReason.RestoredPathMismatch, failure.Stop);
        Assert.Contains("rolled back", failure.LogReason);
        Assert.DoesNotContain("NOT confirmed", failure.LogReason);
        Assert.Empty(result.Restored);

        Assert.True(File.Exists(renamed), "the file must go back to the renamed path");
        Assert.False(File.Exists(Path.Combine(dir.Root, "a.mkv")));
        var (basename, _) = await ExecutorTestSeed.ReadFileAsync(db, fileA);
        Assert.Equal("b.mkv", basename);
    }

    [Fact]
    public async Task UndoSaveCommitsWrongAndTheFileCannotGoBack_RowIsLeftWhereTheSaveWroteIt()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileA) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "a.mkv", "Film A");
        File.WriteAllText(Path.Combine(dir.Root, "a.mkv"), "A-bytes");

        var journal = new CoveRevertJournal(db);
        await journal.BeginBatchAsync("run-test", "run-test", RenamerFileKind.Video, DateTime.UtcNow);
        await RenameAToBAsync(db, journal, videoId, fileA, folderPath);

        string renamed = Path.Combine(dir.Root, "b.mkv");
        var batch = await JournalPageReader.ReadWholeUndoTargetAsync(journal);
        Assert.NotNull(batch);
        var result = await new UndoReplayer(
                new ReoccupySlotThenMisreportDataPort(db, renamed), new CapturingEventBus())
            .RevertAsync(batch);

        var failure = Assert.Single(result.Failed);
        Assert.Contains("did not return to the renamed path", failure.LogReason);
        Assert.DoesNotContain("; rolled back", failure.LogReason);

        Assert.True(File.Exists(Path.Combine(dir.Root, "a.mkv")));
        var (basename, _) = await ExecutorTestSeed.ReadFileAsync(db, fileA);
        Assert.Equal("a.mkv", basename);
    }

    [Fact]
    public async Task AnUndoThatStoredAnotherPath_TellsThePageInShort_AndTheLogInFull()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileA) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "a.mkv", "Film A");
        File.WriteAllText(Path.Combine(dir.Root, "a.mkv"), "A-bytes");

        var journal = new CoveRevertJournal(db);
        await journal.BeginBatchAsync(RunId, RunId, RenamerFileKind.Video, DateTime.UtcNow);
        await RenameAToBAsync(db, journal, videoId, fileA, folderPath);

        var log = new CapturingLogger<UndoRun>();
        var replayer = new UndoReplayer(new MisreportingSaveDataPort(db), new CapturingEventBus());
        var caller = FakePrincipalAccessor.WithPermissions(Permissions.VideosRead, Permissions.VideosWrite).Current;
        var result = await new UndoRun(journal, replayer, new RecordingAuthorizationService(), log)
            .RunAsync(caller, default);

        Assert.NotNull(result);
        Assert.Equal(
            "Cove stored a different path than expected (see Cove's log)",
            Assert.Single(result.FailedSample).Reason);
        Assert.Contains(
            log.Entries,
            e => e.Message.Contains($"recomputed Path '{folderPath}/a.mkv.WRONG'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EventPublishThrowsAfterTheUndoCommitted_TheFileStaysAtItsOldPath()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileA) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "a.mkv", "Film A");
        File.WriteAllText(Path.Combine(dir.Root, "a.mkv"), "A-bytes");

        var journal = new CoveRevertJournal(db);
        await journal.BeginBatchAsync(RunId, RunId, RenamerFileKind.Video, DateTime.UtcNow);
        await RenameAToBAsync(db, journal, videoId, fileA, folderPath);

        var batch = await JournalPageReader.ReadWholeUndoTargetAsync(journal);
        Assert.NotNull(batch);
        var bus = new CapturingEventBus { PublishThrow = new InvalidOperationException("bus is down") };
        await new UndoReplayer(new CoveRenamerDataPort(db), bus).RevertAsync(batch);

        var (basename, _) = await ExecutorTestSeed.ReadFileAsync(db, fileA);
        Assert.Equal("a.mkv", basename);
        Assert.True(File.Exists(Path.Combine(dir.Root, "a.mkv")), "the file must be where its row says");
        Assert.False(File.Exists(Path.Combine(dir.Root, "b.mkv")));
    }

    // Through the real planner and executor, so an undo acts on rows that a rename wrote.
    private static async Task<RevertBatch> RenameIntoOneBatchAsync(
        DbContext db, CoveRenamerDataPort port, params int[] entityIds)
    {
        var journal = new CoveRevertJournal(db);
        var options = new RenamerOptions { FilenameTemplate = "$title" };

        await journal.BeginBatchAsync(RunId, RunId, RenamerFileKind.Video, DateTime.UtcNow);
        foreach (int entityId in entityIds)
        {
            var plan = await new RenamerPlanner(port)
                .PlanAsync(RenamerFileKind.Video, entityId, options, default);
            await new RenamerExecutor(port, new CapturingEventBus(), journal, RunId)
                .ExecuteAsync(plan, options);
        }

        var batch = await JournalPageReader.ReadWholeUndoTargetAsync(journal);
        Assert.NotNull(batch);
        return batch!;
    }

    private static async Task RenameAToBAsync(
        DbContext db, CoveRevertJournal journal, int videoId, int fileId, string folderPath)
    {
        var plan = new RenamerPlan(videoId, RenamerFileKind.Video,
        [
            new RenamerPlanItem(fileId, folderPath + "/a.mkv", folderPath + "/b.mkv",
                RenamerStatus.Rename, "b.mkv", folderPath),
        ]);
        var result = await new RenamerExecutor(
                new CoveRenamerDataPort(db), new CapturingEventBus(), journal, RunId)
            .ExecuteAsync(plan, new RenamerOptions());
        Assert.Empty(result.Failed);
    }

    private static async Task<(int videoId, int fileId)> SeedSecondVideoInFolderAsync(
        DbContext db, int folderId, string basename, string title)
    {
        var video = new Video { Title = title, Organized = true };
        db.Set<Video>().Add(video);
        await db.SaveChangesAsync();

        var file = new VideoFile
        {
            Basename = basename,
            ParentFolderId = folderId,
            Format = basename.Contains('.') ? basename[(basename.LastIndexOf('.') + 1)..] : "",
            VideoId = video.Id,
        };
        db.Set<VideoFile>().Add(file);
        await db.SaveChangesAsync();
        return (video.Id, file.Id);
    }
}
