using Renamer.Execution;
using Renamer.Options;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution.Collisions;

public sealed class CaseOnlyRenameTests
{
    [Fact]
    public async Task CaseOnlyRename_OfFileOntoItself_IsCleanRename_NotSuffixed()
    {
        Assert.SkipUnless(PathOps.PathsIgnoreCase, "asserts case-insensitive path semantics");

        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "movie.mkv", "My Film");

        // On a volume that ignores case the target "exists", but it is the source itself.
        File.WriteAllText(Path.Combine(dir.Root, "movie.mkv"), "movie-bytes");

        var plan = new RenamerPlan(videoId, RenamerFileKind.Video,
        [
            new RenamerPlanItem(fileId, folderPath + "/movie.mkv", folderPath + "/Movie.mkv",
                RenamerStatus.Rename, "Movie.mkv", folderPath),
        ]);

        var port = new CoveRenamerDataPort(db);
        var bus = new CapturingEventBus();
        var executor = new RenamerExecutor(port, bus, new CoveRevertJournal(db), "run-test");

        var result = await executor.ExecuteAsync(plan, new RenamerOptions());

        var renamedItem = Assert.Single(result.Renamed);
        Assert.Equal(RenamerStatus.Rename, renamedItem.Status);
        Assert.Empty(result.Skipped);
        Assert.Empty(result.Failed);
        Assert.EndsWith("Movie.mkv", renamedItem.NewPath);
        Assert.DoesNotContain("(1)", renamedItem.NewPath);

        // The row, because File.Exists answers true for both spellings.
        var (basename, path) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal("Movie.mkv", basename);
        Assert.Equal(folderPath + "/Movie.mkv", path);
    }

    [Fact]
    public async Task UndoOfACaseOnlyRename_PutsTheOldSpellingBack()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "Movie.mkv", "My Film");
        File.WriteAllText(Path.Combine(dir.Root, "Movie.mkv"), "movie-bytes");

        var batch = new RevertBatch("run-test", RenamerFileKind.Video,
        [
            new RevertRow("run-test", Seq: 1, videoId, fileId, folderPath + "/movie.mkv", SidecarsJson: ""),
        ]);

        var result = await new UndoReplayer(new CoveRenamerDataPort(db), new CapturingEventBus())
            .RevertAsync(batch);

        Assert.Empty(result.Skipped);
        Assert.Equal(1, result.Undone);
        Assert.Equal("movie.mkv", Path.GetFileName(Assert.Single(Directory.GetFiles(dir.Root))));
        Assert.Equal("movie.mkv", (await ExecutorTestSeed.ReadFileAsync(db, fileId)).basename);
    }

    [Fact]
    public async Task DifferentFileAtCaseVariantName_StillCollides_NoClobber()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, sourceId) =
            await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "other.mkv", "My Film");

        // The file has no row, so only the check on disk can see it.
        File.WriteAllText(Path.Combine(dir.Root, "other.mkv"), "source-bytes");
        File.WriteAllText(Path.Combine(dir.Root, "Movie.mkv"), "different-file-bytes");
        bool caseInsensitiveVolume = File.Exists(Path.Combine(dir.Root, "MOVIE.mkv"));

        var plan = new RenamerPlan(videoId, RenamerFileKind.Video,
        [
            new RenamerPlanItem(sourceId, folderPath + "/other.mkv", folderPath + "/MOVIE.mkv",
                RenamerStatus.Rename, "MOVIE.mkv", folderPath),
        ]);

        var executor = new RenamerExecutor(
            new CoveRenamerDataPort(db), new CapturingEventBus(), new CoveRevertJournal(db), "run-test");

        var result = await executor.ExecuteAsync(plan, new RenamerOptions());

        // Where case matters MOVIE.mkv is a free name.
        string expectedBasename = caseInsensitiveVolume ? "MOVIE (1).mkv" : "MOVIE.mkv";
        var renamed = Assert.Single(result.Renamed);
        Assert.Equal(folderPath + "/" + expectedBasename, renamed.NewPath);
        Assert.Empty(result.Skipped);
        Assert.Empty(result.Failed);

        Assert.Equal("source-bytes", File.ReadAllText(Path.Combine(dir.Root, expectedBasename)));
        Assert.Equal("different-file-bytes", File.ReadAllText(Path.Combine(dir.Root, "Movie.mkv")));
        var (basename, _) = await ExecutorTestSeed.ReadFileAsync(db, sourceId);
        Assert.Equal(expectedBasename, basename);
    }
}
