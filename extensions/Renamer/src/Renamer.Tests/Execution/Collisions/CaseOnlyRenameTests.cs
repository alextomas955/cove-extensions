using System.Diagnostics;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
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

    [Theory]
    [InlineData("acme")]
    // Cove's record has a spelling that is neither the one on disk nor the studio's.
    [InlineData("Acme")]
    public async Task AFileInItsFolderUnderAnotherCase_StaysThere_AndNoSecondFolderRowIsMade(string recorded)
    {
        Assert.SkipUnless(PathOps.PathsIgnoreCase, "asserts case-insensitive path semantics");

        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string root = dir.Root.Replace('\\', '/');
        Directory.CreateDirectory(Path.Combine(dir.Root, "acme"));
        var (_, inPlaceId, inPlaceFile) =
            await ExecutorTestSeed.SeedVideoAsync(db, root + "/" + recorded, "Film.mkv", "Film");
        File.WriteAllText(Path.Combine(dir.Root, "acme", "Film.mkv"), "bytes");
        await GiveStudioAsync(db, "ACME", inPlaceId);

        var bus = new CapturingEventBus();
        await RenameUnderStudioFolderAsync(db, root, "$studio", bus, inPlaceId);

        Assert.Empty(bus.Published);
        Assert.Equal(
            root + "/" + recorded + "/Film.mkv", (await ExecutorTestSeed.ReadFileAsync(db, inPlaceFile)).path);
        Assert.Equal([root + "/" + recorded], await FolderRowsAsync(db));
    }

    [Theory]
    [InlineData("$studio", "acme/Film.mkv")]
    // The folder below does not exist yet, so its own spelling is free.
    [InlineData("$studio/$title", "acme/Film/Film.mkv")]
    public async Task AFileMovedToAFolderThatExistsUnderAnotherCase_IsRecordedUnderTheSpellingOnDisk(
        string folderTemplate, string expected)
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string root = dir.Root.Replace('\\', '/');
        Directory.CreateDirectory(Path.Combine(dir.Root, "acme"));
        Assert.SkipUnless(Directory.Exists(Path.Combine(dir.Root, "ACME")), "the volume is case-sensitive");
        Directory.CreateDirectory(Path.Combine(dir.Root, "incoming"));
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, root + "/incoming", "raw.mkv", "Film");
        File.WriteAllText(Path.Combine(dir.Root, "incoming", "raw.mkv"), "bytes");
        await GiveStudioAsync(db, "ACME", videoId);

        await RenameUnderStudioFolderAsync(db, root, folderTemplate, new CapturingEventBus(), videoId);

        Assert.Equal($"{root}/{expected}", (await ExecutorTestSeed.ReadFileAsync(db, fileId)).path);
        Assert.True(File.Exists($"{root}/{expected}"));
    }

    // An earlier rename can have left a row for the other spelling. Cove's scan looks under the spelling on
    // disk, unless Cove has no row for it.
    [Theory]
    [InlineData(true, "acme")]
    [InlineData(false, "ACME")]
    public async Task AFileMovedToAFolderThatCoveHasUnderAnotherCase_UsesARowThatIsThere(
        bool alsoTheSpellingOnDisk, string expected)
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string root = dir.Root.Replace('\\', '/');
        Directory.CreateDirectory(Path.Combine(dir.Root, "acme"));
        Assert.SkipUnless(Directory.Exists(Path.Combine(dir.Root, "ACME")), "the volume is case-sensitive");
        Directory.CreateDirectory(Path.Combine(dir.Root, "incoming"));
        db.Add(new Folder { Path = root + "/ACME" });
        if (alsoTheSpellingOnDisk)
        {
            db.Add(new Folder { Path = root + "/acme" });
        }

        await db.SaveChangesAsync();
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, root + "/incoming", "raw.mkv", "Film");
        File.WriteAllText(Path.Combine(dir.Root, "incoming", "raw.mkv"), "bytes");
        await GiveStudioAsync(db, "ACME", videoId);
        int before = (await FolderRowsAsync(db)).Count;

        await RenameUnderStudioFolderAsync(db, root, "$studio", new CapturingEventBus(), videoId);

        Assert.Equal($"{root}/{expected}/Film.mkv", (await ExecutorTestSeed.ReadFileAsync(db, fileId)).path);
        Assert.Equal(before, (await FolderRowsAsync(db)).Count);
    }

    [Theory]
    [InlineData("")]
    // The database can leave the case of an accented letter as it is.
    [InlineData("/Éveillé")]
    public async Task AFileMovedToAFolderThatCoveHasUnderAThirdSpelling_UsesThatRow_AndNoSecondIsMade(string library)
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string root = dir.Root.Replace('\\', '/') + library;
        Directory.CreateDirectory(root + "/acme");
        Assert.SkipUnless(Directory.Exists(root + "/ACME"), "the volume is case-sensitive");
        Directory.CreateDirectory(root + "/incoming");
        db.Add(new Folder { Path = root + "/Acme" });
        await db.SaveChangesAsync();
        var (_, videoId, fileId) =
            await ExecutorTestSeed.SeedVideoAsync(db, root + "/incoming", "raw.mkv", "Film");
        File.WriteAllText(root + "/incoming/raw.mkv", "bytes");
        await GiveStudioAsync(db, "ACME", videoId);

        await RenameUnderStudioFolderAsync(db, root, "$studio", new CapturingEventBus(), videoId);

        Assert.Equal(root + "/Acme/Film.mkv", (await ExecutorTestSeed.ReadFileAsync(db, fileId)).path);
        Assert.True(File.Exists(root + "/acme/Film.mkv"));
        Assert.Equal(
            [root + "/Acme", root + "/incoming"], (await FolderRowsAsync(db)).Order(StringComparer.Ordinal));
    }

    // A scan can give the row the spelling on disk after the undo journal wrote the old one down.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UndoToAFolderThatCoveSpelledAnewSince_UsesItsRow(bool nameIsTaken)
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string root = dir.Root.Replace('\\', '/');
        Directory.CreateDirectory(root + "/acme");
        Assert.SkipUnless(Directory.Exists(root + "/ACME"), "the volume is case-sensitive");
        Directory.CreateDirectory(root + "/sorted");
        await ExecutorTestSeed.SeedVideoAsync(db, root + "/acme", nameIsTaken ? "raw.mkv" : "other.mkv", "Other");
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, root + "/sorted", "Film.mkv", "Film");
        File.WriteAllText(root + "/sorted/Film.mkv", "bytes");
        var batch = new RevertBatch("run-test", RenamerFileKind.Video,
        [
            new RevertRow("run-test", Seq: 1, videoId, fileId, root + "/Acme/raw.mkv", SidecarsJson: ""),
        ]);

        var result = await new UndoReplayer(new CoveRenamerDataPort(db), new CapturingEventBus())
            .RevertAsync(batch);

        Assert.Equal(
            [root + "/acme", root + "/sorted"], (await FolderRowsAsync(db)).Order(StringComparer.Ordinal));
        Assert.Empty(result.Failed);
        Assert.Equal(nameIsTaken ? 0 : 1, result.Undone);
        Assert.Equal(!nameIsTaken, File.Exists(root + "/acme/raw.mkv"));
        if (nameIsTaken)
        {
            Assert.Equal(UndoStopReason.OriginalLocationOccupied, Assert.Single(result.Skipped).Stop);
        }
    }

    [Fact]
    public async Task ACaseSensitiveFolder_KeepsTwoSpellingsApart()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "only Windows can make one folder case-sensitive");

        using var dir = new TempDir();
        using (var fsutil = Process.Start(new ProcessStartInfo(
            "fsutil.exe", ["file", "setCaseSensitiveInfo", dir.Root, "enable"])
        { RedirectStandardOutput = true })!)
        {
            await fsutil.WaitForExitAsync(TestContext.Current.CancellationToken);
        }

        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string root = dir.Root.Replace('\\', '/');
        Directory.CreateDirectory(root + "/acme");
        Assert.SkipWhen(Directory.Exists(root + "/ACME"), "this Windows does not allow it");
        var other = new Folder { Path = root + "/Acme" };
        db.Add(other);
        await db.SaveChangesAsync();

        int id = await new CoveRenamerDataPort(db).GetOrCreateFolderIdAsync(root + "/acme");

        Assert.NotEqual(other.Id, id);
        Assert.Equal([root + "/Acme", root + "/acme"], (await FolderRowsAsync(db)).Order(StringComparer.Ordinal));
    }

    // The name without the number is taken on disk by a file that Cove has under the other spelling.
    [Fact]
    public async Task ANumberedFileInAFolderThatCoveHasTwice_IsNotRenamedToItsOwnNameEachTime()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string root = dir.Root.Replace('\\', '/');
        Directory.CreateDirectory(Path.Combine(dir.Root, "acme"));
        Assert.SkipUnless(Directory.Exists(Path.Combine(dir.Root, "ACME")), "the volume is case-sensitive");
        db.Add(new Folder { Path = root + "/acme" });
        await db.SaveChangesAsync();
        await ExecutorTestSeed.SeedVideoAsync(db, root + "/ACME", "Film.mkv", "Film");
        int otherFolder = (await db.Set<Folder>().AsNoTracking().FirstAsync(f => f.Path == root + "/ACME")).Id;
        var (_, numberedId, numberedFile) =
            await ExecutorTestSeed.SeedVideoAsync(db, root + "/acme/new", "Film (1).mkv", "Film");
        await db.Set<VideoFile>().Where(f => f.Id == numberedFile)
            .ExecuteUpdateAsync(set => set.SetProperty(f => f.ParentFolderId, otherFolder));
        db.ChangeTracker.Clear();
        File.WriteAllText(Path.Combine(dir.Root, "acme", "Film.mkv"), "first");
        File.WriteAllText(Path.Combine(dir.Root, "acme", "Film (1).mkv"), "second");
        await GiveStudioAsync(db, "ACME", numberedId);
        await RenameUnderStudioFolderAsync(db, root, "$studio", new CapturingEventBus(), numberedId);

        var again = new CapturingEventBus();
        await RenameUnderStudioFolderAsync(db, root, "$studio", again, numberedId);

        Assert.Empty(again.Published);
        Assert.Equal("second", File.ReadAllText(Path.Combine(dir.Root, "acme", "Film (1).mkv")));
    }

    [Fact]
    public async Task ANumberedFileWhosePlainNameIsTakenAfterThePlan_KeepsItsName_AndNoRenameIsReported()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "Film (1).mkv", "Film");
        File.WriteAllText(Path.Combine(dir.Root, "Film (1).mkv"), "numbered");
        // The plan below was made while this name was free.
        File.WriteAllText(Path.Combine(dir.Root, "Film.mkv"), "newcomer");
        var plan = new RenamerPlan(videoId, RenamerFileKind.Video,
        [
            new RenamerPlanItem(fileId, folderPath + "/Film (1).mkv", folderPath + "/Film.mkv",
                RenamerStatus.Rename, "Film.mkv", folderPath),
        ]);
        var bus = new CapturingEventBus();

        var result = await new RenamerExecutor(
                new CoveRenamerDataPort(db), bus, new CoveRevertJournal(db), "run-test")
            .ExecuteAsync(plan, new RenamerOptions());

        Assert.Empty(result.Renamed);
        Assert.Equal(RenamerStatus.NoOp, Assert.Single(result.Skipped).Status);
        Assert.Empty(bus.Published);
        Assert.Equal("numbered", File.ReadAllText(Path.Combine(dir.Root, "Film (1).mkv")));
    }

    private static async Task GiveStudioAsync(DbContext db, string name, int videoId)
    {
        (await db.Set<Video>().FirstAsync(v => v.Id == videoId)).Studio = new Studio { Name = name };
        await db.SaveChangesAsync();
    }

    private static async Task RenameUnderStudioFolderAsync(
        DbContext db, string root, string folderTemplate, CapturingEventBus bus, int videoId)
    {
        var options = new RenamerOptions
        {
            FilenameTemplate = "$title",
            FolderRoot = root,
            FolderTemplate = folderTemplate,
            SameVolumeConcurrency = 1,
        };
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            () => CoveContextFactory.NewContextBeside(db), options, [root], bus);
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], new FakeJobProgress(), default);
    }

    private static Task<List<string>> FolderRowsAsync(DbContext db)
        => db.Set<Folder>().AsNoTracking().Select(f => f.Path).ToListAsync();
}
