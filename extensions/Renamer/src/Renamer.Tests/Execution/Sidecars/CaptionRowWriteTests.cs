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
