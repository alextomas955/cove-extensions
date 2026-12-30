using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution.Sidecars;

public sealed class CaptionRowWriteTests
{
    [Fact]
    public async Task ARenamedCaption_HasItsRowWritten_WhenNothingHasLoadedTheFilesCaptions()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "clip.mkv", "Film A");

        db.Set<VideoCaption>().Add(new VideoCaption
        {
            FileId = fileId,
            Filename = "clip.en.vtt",
            LanguageCode = "en",
            CaptionType = "vtt",
        });
        await db.SaveChangesAsync();
        int captionId = await db.Set<VideoCaption>().Where(c => c.FileId == fileId)
            .Select(c => c.Id).SingleAsync();

        File.WriteAllText(Path.Combine(dir.Root, "clip.mkv"), "video");
        File.WriteAllText(Path.Combine(dir.Root, "clip.en.vtt"), "caption");

        // A tracked caption would fill the file's Captions, which no production read does.
        db.ChangeTracker.Clear();

        var result = await RealExecutor(db).ExecuteAsync(
            Plan(videoId, fileId, folderPath, "clip.mkv", "Film A.mkv"), new RenamerOptions());

        Assert.Single(result.Renamed);
        Assert.True(File.Exists(Path.Combine(dir.Root, "Film A.en.vtt")), "the caption file moves");

        db.ChangeTracker.Clear();
        string stored = await db.Set<VideoCaption>().AsNoTracking()
            .Where(c => c.Id == captionId).Select(c => c.Filename).SingleAsync();
        Assert.Equal("Film A.en.vtt", stored);
    }

    // A subtitle left behind is lost in Cove, because Cove looks for it in the folder of its video.
    [Fact]
    public async Task TwoFilesWithOneTitle_EachKeepTheirSubtitle_AndTheNextPlanChangesNothing()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (folderId, videoId, first) = await ExecutorTestSeed.SeedVideoAsync(
            db, dir.Root.Replace('\\', '/'), "one.mkv", "My Film");
        await ExecutorTestSeed.SeedAdditionalFileAsync(db, folderId, videoId, "two.mp4");
        int second = await db.Set<VideoFile>().Where(f => f.Basename == "two.mp4").Select(f => f.Id).SingleAsync();
        foreach (var (fileId, name) in new[] { (first, "one"), (second, "two") })
        {
            db.Set<VideoCaption>().Add(new VideoCaption
            {
                FileId = fileId,
                Filename = name + ".en.srt",
                LanguageCode = "en",
                CaptionType = "srt",
            });
            dir.Touch(name + ".en.srt", name);
        }

        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        dir.Touch("one.mkv", "one");
        dir.Touch("two.mp4", "two");
        var options = new RenamerOptions { FilenameTemplate = "$title" };
        var planner = new RenamerPlanner(new CoveRenamerDataPort(db));

        await RealExecutor(db).ExecuteAsync(
            await planner.PlanAsync(
                RenamerFileKind.Video, videoId, options, default), options);

        db.ChangeTracker.Clear();
        var captions = await db.Set<VideoCaption>().AsNoTracking().OrderBy(c => c.FileId)
            .Select(c => c.Filename).ToListAsync();
        Assert.Equal(["My Film.en.srt", "My Film (1).en.srt"], captions);
        Assert.Equal(["one", "two"], captions.Select(name => File.ReadAllText(Path.Combine(dir.Root, name))));
        var next = await planner.PlanAsync(RenamerFileKind.Video, videoId, options, default);
        Assert.All(next.Items, item => Assert.Equal(RenamerStatus.NoOp, item.Status));
    }

    [Fact]
    public async Task ASubtitleNameTakenSinceThePlan_GivesTheVideoAndItsSubtitleANumber()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "clip.mkv", "Film A");
        db.Set<VideoCaption>().Add(new VideoCaption
        {
            FileId = fileId,
            Filename = "clip.en.vtt",
            LanguageCode = "en",
            CaptionType = "vtt",
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        dir.Touch("clip.mkv", "video");
        dir.Touch("clip.en.vtt", "caption");
        dir.Touch("Film A.en.vtt", "other");

        await RealExecutor(db).ExecuteAsync(
            Plan(videoId, fileId, folderPath, "clip.mkv", "Film A.mkv"), new RenamerOptions());

        Assert.Equal("video", File.ReadAllText(Path.Combine(dir.Root, "Film A (1).mkv")));
        Assert.Equal("caption", File.ReadAllText(Path.Combine(dir.Root, "Film A (1).en.vtt")));
        Assert.Equal("other", File.ReadAllText(Path.Combine(dir.Root, "Film A.en.vtt")));
    }

    private static RenamerPlan Plan(
        int videoId, int fileId, string folderPath, string oldBasename, string newBasename)
        => new(videoId, RenamerFileKind.Video,
        [
            new RenamerPlanItem(fileId, folderPath + "/" + oldBasename, folderPath + "/" + newBasename,
                RenamerStatus.Rename, newBasename, folderPath),
        ]);

    private static RenamerExecutor RealExecutor(DbContext db)
        => new(new CoveRenamerDataPort(db), new CapturingEventBus(), new CoveRevertJournal(db), "run-test");
}
