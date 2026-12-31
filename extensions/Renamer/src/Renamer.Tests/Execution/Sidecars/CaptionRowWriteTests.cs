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

    // Cove lists the subtitle under both files.
    [Fact]
    public async Task TwoFilesThatShareOneSubtitle_GetNoNumber_AndTheNextPlanChangesNothing()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (folderId, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(
            db, dir.Root.Replace('\\', '/'), "Beach.mkv", "Sunset");
        await ExecutorTestSeed.SeedAdditionalFileAsync(db, folderId, videoId, "Beach.mp4");
        db.Set<VideoCaption>().AddRange(
            (await db.Set<VideoFile>().ToListAsync()).Select(f => new VideoCaption
            {
                FileId = f.Id,
                Filename = "Beach.en.srt",
                LanguageCode = "en",
                CaptionType = "srt",
            }));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        foreach (string name in new[] { "Beach.mkv", "Beach.mp4", "Beach.en.srt" })
        {
            dir.Touch(name, name);
        }

        var options = new RenamerOptions { FilenameTemplate = "$title" };
        var planner = new RenamerPlanner(new CoveRenamerDataPort(db));
        await RealExecutor(db).ExecuteAsync(
            await planner.PlanAsync(RenamerFileKind.Video, videoId, options, default), options);

        Assert.Equal(
            ["Sunset.en.srt", "Sunset.mkv", "Sunset.mp4"],
            Directory.GetFiles(dir.Root).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        db.ChangeTracker.Clear();
        var next = await planner.PlanAsync(RenamerFileKind.Video, videoId, options, default);
        Assert.All(next.Items, item => Assert.Equal(RenamerStatus.NoOp, item.Status));
    }

    [Theory]
    [InlineData(".en.vtt", "Film A (1).mkv")]
    // The plan cannot tell whose subtitle this is.
    [InlineData(" (English).vtt", "Film A.mkv")]
    public async Task ASubtitleNameThatIsTaken_GivesTheVideoAndItsSubtitleANumber(string ending, string planned)
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "clip.mkv", "Film A");
        db.Set<VideoCaption>().Add(new VideoCaption
        {
            FileId = fileId,
            Filename = "clip" + ending,
            LanguageCode = "en",
            CaptionType = "vtt",
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        dir.Touch("clip.mkv", "video");
        dir.Touch("clip" + ending, "caption");
        dir.Touch("Film A" + ending, "other");
        var options = new RenamerOptions { FilenameTemplate = "$title" };

        var plan = await new RenamerPlanner(new CoveRenamerDataPort(db))
            .PlanAsync(RenamerFileKind.Video, videoId, options, default);
        Assert.Equal(planned, Assert.Single(plan.Items).NewBasename);
        await RealExecutor(db).ExecuteAsync(plan, options);

        Assert.Equal("video", File.ReadAllText(Path.Combine(dir.Root, "Film A (1).mkv")));
        Assert.Equal("caption", File.ReadAllText(Path.Combine(dir.Root, "Film A (1)" + ending)));
        Assert.Equal("other", File.ReadAllText(Path.Combine(dir.Root, "Film A" + ending)));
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
