using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution.Undo;

public sealed class UndoSidecarRestoreTests
{
    private static readonly DateTime Opened = new(2026, 8, 11, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ANeighbourThatRodeAlong_ComesBackToItsOriginalNameAndFolder()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "clip.mkv", "My Film");

        File.WriteAllText(Path.Combine(dir.Root, "clip.mkv"), "video");
        File.WriteAllText(Path.Combine(dir.Root, "clip.srt"), "subs");

        var options = new RenamerOptions { FilenameTemplate = "$title", AssociatedExtensions = ["srt"] };
        var run = await RenameThenUndoAsync(db, "neighbour-run", videoId, options);

        Assert.Equal(1, run.Undone);
        Assert.Empty(run.Failed);
        Assert.Empty(run.Skipped);

        Assert.True(File.Exists(Path.Combine(dir.Root, "clip.srt")), "the neighbour is back at its original name");
        Assert.Equal("subs", File.ReadAllText(Path.Combine(dir.Root, "clip.srt")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "My Film.srt")));

        var (basename, path) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal("clip.mkv", basename);
        Assert.Equal(folderPath + "/clip.mkv", path);
    }

    [Fact]
    public async Task ATrackedCaption_ComesBackOnDiskAndItsStoredFilenameIsWrittenBack()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "clip.mkv", "My Film");
        int captionId = await SeedCaptionAsync(db, fileId, "clip.en.vtt");

        File.WriteAllText(Path.Combine(dir.Root, "clip.mkv"), "video");
        File.WriteAllText(Path.Combine(dir.Root, "clip.en.vtt"), "caption");

        string afterRename = "";
        var run = await RenameThenUndoAsync(
            db, "caption-run", videoId, new RenamerOptions { FilenameTemplate = "$title" },
            betweenRenameAndUndo: async () => afterRename = await ReadCaptionFilenameAsync(db, captionId));

        // Without this a pair that never wrote would pass too.
        Assert.Equal("My Film.en.vtt", afterRename);

        Assert.Equal(1, run.Undone);

        Assert.True(File.Exists(Path.Combine(dir.Root, "clip.en.vtt")), "the caption file is back");
        Assert.Equal("caption", File.ReadAllText(Path.Combine(dir.Root, "clip.en.vtt")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "My Film.en.vtt")));

        Assert.Equal("clip.en.vtt", await ReadCaptionFilenameAsync(db, captionId));
    }

    // An automatic rename can run while an undo works through its list.
    [Fact]
    public async Task ACaptionThatALaterRenameMoved_StillComesBackWithItsVideo()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(
            db, dir.Root.Replace('\\', '/'), "clip.mkv", "My Film");
        int captionId = await SeedCaptionAsync(db, fileId, "clip.en.vtt");
        dir.Touch("clip.mkv", "video");
        dir.Touch("clip.en.vtt", "caption");
        var options = new RenamerOptions { FilenameTemplate = "$title" };

        var run = await RenameThenUndoAsync(db, "first", videoId, options, betweenRenameAndUndo: async () =>
        {
            await db.Set<Video>().ExecuteUpdateAsync(v => v.SetProperty(x => x.Title, "Later"));
            db.ChangeTracker.Clear();
            var port = new CoveRenamerDataPort(db);
            await using var journal = new CoveRevertJournal(db);
            // Older, so that the undo takes the first rename.
            await journal.BeginBatchAsync("second", "second", RenamerFileKind.Video, Opened.AddHours(-1));
            var plan = await new RenamerPlanner(port).PlanAsync(RenamerFileKind.Video, videoId, options, default);
            await new RenamerExecutor(port, new CapturingEventBus(), journal, "second").ExecuteAsync(plan, options);
            Assert.True(File.Exists(Path.Combine(dir.Root, "Later.en.vtt")));
        });

        Assert.Equal(1, run.Undone);
        Assert.Empty(run.Warnings);
        Assert.Equal(
            ["clip.en.vtt", "clip.mkv"],
            Directory.GetFiles(dir.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("clip.en.vtt", await ReadCaptionFilenameAsync(db, captionId));
    }

    [Fact]
    public async Task ANeighbourWhoseOriginalSlotIsTaken_LeavesTheEntryRestoredWithAWarningNamingIt()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "clip.mkv", "My Film");

        File.WriteAllText(Path.Combine(dir.Root, "clip.mkv"), "video");
        File.WriteAllText(Path.Combine(dir.Root, "clip.srt"), "subs");

        var options = new RenamerOptions { FilenameTemplate = "$title", AssociatedExtensions = ["srt"] };
        var run = await RenameThenUndoAsync(db, "stranded-run", videoId, options, betweenRenameAndUndo: () =>
        {
            // The refusal to overwrite this must not stop the video from going back.
            File.WriteAllText(Path.Combine(dir.Root, "clip.srt"), "someone else's subs");
            return Task.CompletedTask;
        });

        Assert.Equal(1, run.Undone);
        Assert.Empty(run.Failed);
        Assert.Empty(run.Skipped);

        var warning = Assert.Single(run.Warnings);
        Assert.Equal(fileId, warning.FileId);
        Assert.Contains("clip.srt", warning.Detail, StringComparison.Ordinal);

        Assert.True(File.Exists(Path.Combine(dir.Root, "clip.mkv")));
        var (basename, path) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal("clip.mkv", basename);
        Assert.Equal(folderPath + "/clip.mkv", path);

        Assert.Equal("someone else's subs", File.ReadAllText(Path.Combine(dir.Root, "clip.srt")));
        Assert.True(File.Exists(Path.Combine(dir.Root, "My Film.srt")), "the stranded sidecar stays where it is");
    }

    [Fact]
    public async Task ACaptionWhoseFileCouldNotComeBack_KeepsItsCurrentStoredFilename()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "clip.mkv", "My Film");
        int captionId = await SeedCaptionAsync(db, fileId, "clip.en.vtt");

        File.WriteAllText(Path.Combine(dir.Root, "clip.mkv"), "video");
        File.WriteAllText(Path.Combine(dir.Root, "clip.en.vtt"), "caption");

        var options = new RenamerOptions { FilenameTemplate = "$title" };
        var run = await RenameThenUndoAsync(db, "caption-stranded-run", videoId, options, betweenRenameAndUndo: () =>
        {
            File.WriteAllText(Path.Combine(dir.Root, "clip.en.vtt"), "someone else's caption");
            return Task.CompletedTask;
        });

        Assert.Equal(1, run.Undone);
        Assert.Single(run.Warnings);

        // The caption's file still has the renamed name, so the row must say so too.
        Assert.True(File.Exists(Path.Combine(dir.Root, "My Film.en.vtt")));
        Assert.Equal("My Film.en.vtt", await ReadCaptionFilenameAsync(db, captionId));
    }

    private static async Task<UndoReplayer.UndoRunResult> RenameThenUndoAsync(
        DbContext db, string runId, int videoId, RenamerOptions options,
        Func<Task>? betweenRenameAndUndo = null)
    {
        var port = new CoveRenamerDataPort(db);
        await using var journal = new CoveRevertJournal(db);
        await journal.BeginBatchAsync(runId, runId, RenamerFileKind.Video, Opened);

        var plan = await new RenamerPlanner(port).PlanAsync(RenamerFileKind.Video, videoId, options, default);
        var forward = await new RenamerExecutor(port, new CapturingEventBus(), journal, runId)
            .ExecuteAsync(plan, options);
        Assert.Single(forward.Renamed);

        if (betweenRenameAndUndo is not null)
        {
            await betweenRenameAndUndo();
        }

        var batch = await JournalPageReader.ReadWholeUndoTargetAsync(journal);
        Assert.NotNull(batch);

        return await new UndoReplayer(port, new CapturingEventBus()).RevertAsync(batch);
    }

    private static async Task<int> SeedCaptionAsync(DbContext db, int fileId, string filename)
    {
        var caption = new VideoCaption
        {
            FileId = fileId,
            Filename = filename,
            LanguageCode = "en",
            CaptionType = "vtt",
        };
        db.Set<VideoCaption>().Add(caption);
        await db.SaveChangesAsync();

        // A tracked caption would fill the file's Captions, which no production read does.
        db.ChangeTracker.Clear();
        return caption.Id;
    }

    private static async Task<string> ReadCaptionFilenameAsync(DbContext db, int captionId)
    {
        var caption = await db.Set<VideoCaption>().AsNoTracking().FirstAsync(c => c.Id == captionId);
        return caption.Filename;
    }
}
