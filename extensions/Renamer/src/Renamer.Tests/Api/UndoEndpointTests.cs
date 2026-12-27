using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Events;
using Microsoft.EntityFrameworkCore;
using Renamer.Contracts;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Tests.TestSupport;
using static Renamer.Tests.TestSupport.HttpResultUnwrap;

namespace Renamer.Tests.Api;

public sealed class UndoEndpointTests
{
    private static readonly RenamerOptions TitleOptions = new() { FilenameTemplate = "$title" };



    [Fact]
    public async Task Undo_RoundTrip_RestoresDiskAndDb_PublishesEntityEvent_AndConsumesBatch()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        // Keeps the video id apart from the file id. The undo event must carry the video id.
        db.Set<Video>().Add(new Video { Title = "decoy", Organized = true });
        await db.SaveChangesAsync();
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw clip.mkv", "My Film");
        Assert.NotEqual(videoId, fileId);

        string oldFull = Path.Combine(dir.Root, "raw clip.mkv");
        string newFull = Path.Combine(dir.Root, "My Film.mkv");
        File.WriteAllText(oldFull, "video-bytes");

        var bus = new CapturingEventBus();
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, TitleOptions, bus);

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], new FakeJobProgress(), default);
        Assert.True(File.Exists(newFull));
        Assert.False(File.Exists(oldFull));
        bus.Published.Clear();

        var principal = FakePrincipalAccessor.WithPermissions(Permissions.VideosRead, Permissions.VideosWrite);
        var result = await ext.UndoAsync(principal, new RecordingAuthorizationService(), default);

        Assert.Equal(200, StatusOf(result));
        var undo = ValueOf<UndoResult>(result);
        Assert.Equal(1, undo.Undone);
        Assert.Empty(undo.FailedSample);
        Assert.Equal(0, undo.FailedCount);
        Assert.Empty(undo.SkippedSample);
        Assert.Equal(0, undo.SkippedCount);

        Assert.True(File.Exists(oldFull), "file restored to its old path");
        Assert.False(File.Exists(newFull), "the new path is gone after undo");
        Assert.Equal("video-bytes", File.ReadAllText(oldFull));

        var (basename, path) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal("raw clip.mkv", basename);
        Assert.Equal(folderPath + "/raw clip.mkv", path);

        var evt = Assert.IsType<EntityEvent>(Assert.Single(bus.Published));
        Assert.Equal(EventType.VideoUpdated, evt.Type);
        Assert.Equal("Video", evt.EntityType);
        Assert.Equal(videoId, evt.EntityId);
        Assert.NotEqual(fileId, evt.EntityId);

        var second = await ext.UndoAsync(principal, new RecordingAuthorizationService(), default);
        var secondUndo = ValueOf<UndoResult>(second);
        Assert.Equal(0, secondUndo.Undone);
        Assert.Empty(secondUndo.FailedSample);
        Assert.Equal(0, secondUndo.FailedCount);
        Assert.Empty(secondUndo.SkippedSample);
        Assert.Equal(0, secondUndo.SkippedCount);
    }

    [Fact]
    public async Task Undo_ImageBatch_PublishesImageUpdated_KindFromHeader_NoVideoDefault()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        db.Set<Image>().Add(new Image { Title = "decoy", Organized = true });
        await db.SaveChangesAsync();
        var (_, imageId, fileId) = await ExecutorTestSeed.SeedImageAsync(
            db, folderPath, "raw shot.jpg", "My Photo");
        Assert.NotEqual(imageId, fileId);

        string oldFull = Path.Combine(dir.Root, "raw shot.jpg");
        string newFull = Path.Combine(dir.Root, "My Photo.jpg");
        File.WriteAllText(oldFull, "image-bytes");

        var bus = new CapturingEventBus();
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, TitleOptions, bus);

        await ext.RunRenamerBatchAsync(RenamerFileKind.Image, [imageId], new FakeJobProgress(), default);
        Assert.True(File.Exists(newFull));
        bus.Published.Clear();

        var result = await ext.UndoAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.ImagesRead, Permissions.ImagesWrite),
            new RecordingAuthorizationService(), default);
        Assert.Equal(1, ValueOf<UndoResult>(result).Undone);

        var evt = Assert.IsType<EntityEvent>(Assert.Single(bus.Published));
        Assert.Equal(EventType.ImageUpdated, evt.Type);
        Assert.Equal("Image", evt.EntityType);
        Assert.Equal(imageId, evt.EntityId);

        Assert.True(File.Exists(oldFull), "image restored to OLD");
        Assert.False(File.Exists(newFull), "NEW gone after undo");
    }

    [Fact]
    public async Task Undo_EmptyLog_IsCleanNoOp()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, new RenamerOptions());

        var result = await ext.UndoAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead, Permissions.VideosWrite),
            new RecordingAuthorizationService(), default);

        Assert.Equal(200, StatusOf(result));
        var undo = ValueOf<UndoResult>(result);
        Assert.Equal(0, undo.Undone);
        Assert.Empty(undo.FailedSample);
        Assert.Equal(0, undo.FailedCount);
        Assert.Empty(undo.SkippedSample);
        Assert.Equal(0, undo.SkippedCount);
    }

    [Fact]
    public async Task Undo_BatchOlderThanTheRetentionWindow_RestoresNothing_AndTheFileStaysRenamed()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw clip.mkv", "My Film");

        string oldFull = Path.Combine(dir.Root, "raw clip.mkv");
        string newFull = Path.Combine(dir.Root, "My Film.mkv");
        File.WriteAllText(oldFull, "video-bytes");

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, TitleOptions, new CapturingEventBus());

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], new FakeJobProgress(), default);
        Assert.True(File.Exists(newFull));

        // Back-dated, because the handler reads the real clock.
        var batch = await db.Set<RevertBatchEntity>().SingleAsync();
        batch.OpenedAtUtcTicks =
            (DateTime.UtcNow - CoveRevertJournal.RetentionWindow - TimeSpan.FromMinutes(1)).Ticks;
        await db.SaveChangesAsync();

        var result = await ext.UndoAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead, Permissions.VideosWrite),
            new RecordingAuthorizationService(), default);

        Assert.Equal(200, StatusOf(result));
        var undo = ValueOf<UndoResult>(result);
        Assert.Equal(0, undo.Undone);

        Assert.True(File.Exists(newFull), "the expired batch was replayed and moved the file back");
        Assert.False(File.Exists(oldFull));
        var (basename, _) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal("My Film.mkv", basename);
    }

    [Fact]
    public async Task LastBatch_IsEmptyFirst_ThenReportsTheRename_ThenIsConsumedOnceUndone()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw.mkv", "My Film");
        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, TitleOptions, new CapturingEventBus());

        var empty = ValueOf<LastBatchSummary>(await ext.LastBatchAsync(default));
        Assert.False(empty.HasBatch);
        Assert.Equal(0, empty.Count);

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], new FakeJobProgress(), default);

        var summary = ValueOf<LastBatchSummary>(await ext.LastBatchAsync(default));
        Assert.True(summary.HasBatch);
        Assert.Equal(1, summary.Count);
        Assert.False(summary.Consumed);
        Assert.True(summary.WrittenAtUtcTicks > 0);

        await ext.UndoAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead, Permissions.VideosWrite),
            new RecordingAuthorizationService(), default);
        var consumed = ValueOf<LastBatchSummary>(await ext.LastBatchAsync(default));
        Assert.True(consumed.HasBatch);
        Assert.True(consumed.Consumed);
    }

    // Checked against the purge itself. A copy of the window here could disagree with it.
    [Fact]
    public async Task LastBatch_AdvertisesTheExpiryThePurgeActuallyEnforces()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw.mkv", "My Film");
        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, TitleOptions, new CapturingEventBus());

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], new FakeJobProgress(), default);

        var summary = ValueOf<LastBatchSummary>(await ext.LastBatchAsync(default));
        Assert.True(summary.ExpiresAtUtcTicks > summary.WrittenAtUtcTicks);

        var expiresAt = new DateTime(summary.ExpiresAtUtcTicks, DateTimeKind.Utc);

        // The purge deletes only what opened before the cutoff, so at that moment the batch is still there.
        await new CoveRevertJournal(db).PurgeExpiredAsync(expiresAt);
        Assert.True(ValueOf<LastBatchSummary>(await ext.LastBatchAsync(default)).HasBatch);

        await new CoveRevertJournal(db).PurgeExpiredAsync(expiresAt.AddTicks(1));
        Assert.False(ValueOf<LastBatchSummary>(await ext.LastBatchAsync(default)).HasBatch);
    }

    [Fact]
    public async Task Undo_OfATextBatch_IsAllowedForACallerHoldingOnlyTheTextPermissions()
    {
        // A caller whose only kind is text. The check before the journal is read must know every kind.
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, textId, _) = await ExecutorTestSeed.SeedTextAsync(
            db, folderPath, "raw scan.pdf", "A Manual");

        string oldFull = Path.Combine(dir.Root, "raw scan.pdf");
        string newFull = Path.Combine(dir.Root, "A Manual.pdf");
        File.WriteAllText(oldFull, "text-bytes");

        var bus = new CapturingEventBus();
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, TitleOptions, bus);

        await ext.RunRenamerBatchAsync(RenamerFileKind.Text, [textId], new FakeJobProgress(), default);
        Assert.True(File.Exists(newFull));

        var textsOnly = FakePrincipalAccessor.WithPermissions(Permissions.TextsRead, Permissions.TextsWrite);
        var result = await ext.UndoAsync(textsOnly, new RecordingAuthorizationService(), default);

        Assert.Equal(1, ValueOf<UndoResult>(result).Undone);
        Assert.True(File.Exists(oldFull), "file restored to old path");
    }
}
