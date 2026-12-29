using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution.Sidecars;

// Cove can list one subtitle file twice: as a caption of the video and as a text item of its own.
public sealed class SubtitleTextItemTests
{
    // One at a time, because every scope here gets the same context.
    private static readonly RenamerOptions Sorted = new()
    {
        FilenameTemplate = "$title",
        FolderTemplate = "sorted",
        SameVolumeConcurrency = 1,
    };

    [Fact]
    public async Task ATextItemThatIsASubtitleOfAVideo_IsNotRenamedOnItsOwn()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var seeded = await SeedAsync(dir, db);
        int notes = await AddTextAsync(db, seeded.FolderId, "notes.srt", "Notes");
        dir.Touch("notes.srt");

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, Sorted, seeded.Folder);
        var ids = await db.Set<TextDocument>().Select(t => t.Id).ToListAsync();
        await ext.RunRenamerBatchAsync(RenamerFileKind.Text, ids, new FakeJobProgress(), default);

        Assert.True(File.Exists(Path.Combine(dir.Root, "raw.en.srt")));
        Assert.Equal(seeded.Folder + "/raw.en.srt", await PathOfAsync(db, seeded.TextFileId));
        Assert.Equal(seeded.Folder + "/sorted/Notes.srt", await PathOfAsync(db, notes));
    }

    [Fact]
    public async Task TheTextItem_FollowsTheSubtitle_AndAnUndoBringsItBack()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var seeded = await SeedAsync(dir, db);
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(db, Sorted, seeded.Folder);

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [seeded.VideoId], new FakeJobProgress(), default);

        Assert.True(File.Exists(Path.Combine(dir.Root, "sorted", "My Film.en.srt")));
        Assert.Equal(seeded.Folder + "/sorted/My Film.en.srt", await PathOfAsync(db, seeded.TextFileId));

        await ext.UndoAsync(
            FakePrincipalAccessor.WithPermissions("videos.read", "videos.write"),
            new RecordingAuthorizationService(), default);

        Assert.True(File.Exists(Path.Combine(dir.Root, "raw.en.srt")));
        Assert.Equal(seeded.Folder + "/raw.en.srt", await PathOfAsync(db, seeded.TextFileId));
    }

    // The row can be left from a file that is gone. Cove allows one row for each name in a folder.
    [Fact]
    public async Task ARowThatAlreadyHasTheNewName_LeavesTheTextItemAsItIs_AndTheVideoIsStillRenamed()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var seeded = await SeedAsync(dir, db);
        await AddTextAsync(db, seeded.FolderId, "My Film.en.srt", "Gone");
        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(
            db, new RenamerOptions { FilenameTemplate = "$title" }, seeded.Folder);

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [seeded.VideoId], new FakeJobProgress(), default);

        Assert.Equal(seeded.Folder + "/My Film.mkv", await PathOfAsync(db, seeded.VideoFileId));
        Assert.Equal(seeded.Folder + "/raw.en.srt", await PathOfAsync(db, seeded.TextFileId));
    }

    [Fact]
    public async Task WhenTheVideoGoesBack_TheTextItemGoesBackToo()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var seeded = await SeedAsync(dir, db);
        var options = new RenamerOptions { FilenameTemplate = "$title" };
        var plan = await new RenamerPlanner(new CoveRenamerDataPort(db))
            .PlanAsync(RenamerFileKind.Video, seeded.VideoId, options, default);

        var result = await new RenamerExecutor(
                new MisreportingSaveDataPort(db), new CapturingEventBus(), new CoveRevertJournal(db), "run")
            .ExecuteAsync(plan, options);

        Assert.Contains("rolled back", Assert.Single(result.Failed).Reason);
        Assert.True(File.Exists(Path.Combine(dir.Root, "raw.en.srt")));
        Assert.Equal(seeded.Folder + "/raw.en.srt", await PathOfAsync(db, seeded.TextFileId));
    }

    private sealed record Seeded(string Folder, int FolderId, int VideoId, int VideoFileId, int TextFileId);

    private static async Task<Seeded> SeedAsync(TempDir dir, DbContext db)
    {
        string folder = dir.Root.Replace('\\', '/');
        var (folderId, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, folder, "raw.mkv", "My Film");
        db.Set<VideoCaption>().Add(new VideoCaption { FileId = fileId, Filename = "raw.en.srt" });
        int textFileId = await AddTextAsync(db, folderId, "raw.en.srt", "Subtitle");
        dir.Touch("raw.mkv");
        dir.Touch("raw.en.srt");
        return new Seeded(folder, folderId, videoId, fileId, textFileId);
    }

    private static async Task<int> AddTextAsync(DbContext db, int folderId, string basename, string title)
    {
        var file = new TextFile
        {
            Basename = basename,
            ParentFolderId = folderId,
            Format = "srt",
            TextDocument = new TextDocument { Title = title, Organized = true },
        };
        db.Set<TextFile>().Add(file);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return file.Id;
    }

    private static async Task<string> PathOfAsync(DbContext db, int fileId)
        => (await ExecutorTestSeed.ReadFileAsync(db, fileId)).path;
}
