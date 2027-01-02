using Cove.Core.Entities;
using Cove.Core.Events;
using Microsoft.EntityFrameworkCore;
using Renamer.Jobs;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Jobs;

public sealed class RenamerBatchJobTests
{
    // A context for each scope, because a DbContext is not thread-safe. One worker, because the contexts share
    // one connection.
    private static async Task<RenamerHost> BuildExtensionAsync(DbContext db, IEventBus bus)
    {
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            () => CoveContextFactory.NewContextBeside(db),
            new RenamerOptions { FilenameTemplate = "$title", SameVolumeConcurrency = 1 },
            bus: bus);
        return ext;
    }

    [Fact]
    public async Task EmptyIds_ReportsFinalOne_PerformsZeroRenames()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "keep me.mkv", "Untouched");
        File.WriteAllText(Path.Combine(dir.Root, "keep me.mkv"), "stay");

        var bus = new CapturingEventBus();
        var ext = await BuildExtensionAsync(db, bus);
        var progress = new FakeJobProgress();

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [], progress, default);

        Assert.True(File.Exists(Path.Combine(dir.Root, "keep me.mkv")));
        Assert.Empty(bus.Published);
        Assert.Equal((1d, "Nothing to rename."), Assert.Single(progress.Reports));
    }

    [Fact]
    public async Task ADestinationWhoseDriveIsNotConnected_IsNotCreated_AndTheFileStays()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string source = Path.Combine(dir.Root, "source");
        string unmounted = Path.Combine(dir.Root, "unmounted");
        Directory.CreateDirectory(source);
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(db, source, "raw.mkv", "My Film");
        File.WriteAllText(Path.Combine(source, "raw.mkv"), "bytes");

        var (ext, _) = await ExtensionHarness.CreateWithSharedContextAsync(
            db, new RenamerOptions { FilenameTemplate = "$title", FolderRoot = unmounted }, source, unmounted);
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], new FakeJobProgress(), default);

        Assert.True(File.Exists(Path.Combine(source, "raw.mkv")));
        Assert.False(Directory.Exists(unmounted));
    }

    [Fact]
    public async Task TwoRowsNamingOneSourceFile_RenameNeither_LeaveTheFileAlone()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, v1, file1) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "a.mkv", "First Film");

        // The same directory with a slash at the end, holding a row for the same file.
        var twin = new Folder { Path = folderPath + "/", ModTime = DateTime.UtcNow };
        db.Set<Folder>().Add(twin);
        await db.SaveChangesAsync();
        var video2 = new Video { Title = "Second Film", Organized = true };
        db.Set<Video>().Add(video2);
        await db.SaveChangesAsync();
        int file2 = await ExecutorTestSeed.SeedAdditionalFileAsync(db, twin.Id, video2.Id, "a.mkv");

        File.WriteAllText(Path.Combine(dir.Root, "a.mkv"), "bytes");

        var bus = new CapturingEventBus();
        var ext = await BuildExtensionAsync(db, bus);
        var progress = new FakeJobProgress();

        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [v1, video2.Id], progress, default);

        Assert.True(File.Exists(Path.Combine(dir.Root, "a.mkv")));
        Assert.Equal("bytes", File.ReadAllText(Path.Combine(dir.Root, "a.mkv")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "First Film.mkv")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "Second Film.mkv")));

        var (b1, _) = await ExecutorTestSeed.ReadFileAsync(db, file1);
        var (b2, _) = await ExecutorTestSeed.ReadFileAsync(db, file2);
        Assert.Equal("a.mkv", b1);
        Assert.Equal("a.mkv", b2);

        Assert.Empty(bus.Published);
        Assert.Equal(1d, progress.LastPercent);
    }

    [Fact]
    public async Task TheSameIdTwice_RenamesTheFileOnce()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw.mkv", "First Film");
        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");

        var bus = new CapturingEventBus();
        var ext = await BuildExtensionAsync(db, bus);

        var progress = new FakeJobProgress();
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId, videoId], progress, default);

        Assert.Equal(1d, progress.LastPercent);
        Assert.True(File.Exists(Path.Combine(dir.Root, "First Film.mkv")));
        Assert.False(File.Exists(Path.Combine(dir.Root, "raw.mkv")));
        var (basename, _) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal("First Film.mkv", basename);
        Assert.Single(bus.Published);
    }

    [Fact]
    public async Task TheLastMessage_StatesWhatWasRenamed_SkippedAndFailed()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        (string Basename, string Title)[] videos = [("a.mkv", "Free"), ("b.mkv", ""), ("c.mkv", "Blocked")];
        var ids = await ExecutorTestSeed.SeedVideosAsync(
            db, videos.Length, i => (folderPath, videos[i].Basename, videos[i].Title));
        foreach (var (basename, _) in videos)
        {
            File.WriteAllText(Path.Combine(dir.Root, basename), "bytes");
        }

        await db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER RefuseBlocked BEFORE UPDATE ON files WHEN NEW.\"Basename\" = 'Blocked.mkv' "
                + "BEGIN SELECT RAISE(ABORT, 'refused'); END");

        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            () => CoveContextFactory.NewContextBeside(db),
            new RenamerOptions { FilenameTemplate = "$title", FilenameAsTitle = false, SameVolumeConcurrency = 1 });
        var progress = new FakeJobProgress();
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, ids, progress, default);

        Assert.True(File.Exists(Path.Combine(dir.Root, "Free.mkv")));
        Assert.True(File.Exists(Path.Combine(dir.Root, "c.mkv")));
        Assert.Equal(
            (1d, "1 file renamed, 1 skipped, 1 failed. Cove's log says why."),
            progress.Reports[^1]);
    }

    [Fact]
    public async Task ASelectionWhereEveryItemIsSkipped_SaysSo_AndNotThatNothingNeededRenaming()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(db, dir.Root, "gone.mkv", "My Film");

        var ext = await BuildExtensionAsync(db, new CapturingEventBus());
        var progress = new FakeJobProgress();
        await ext.RunRenamerBatchAsync(RenamerFileKind.Video, [videoId], progress, default);

        Assert.Equal((1d, "No files renamed, 1 skipped."), progress.Reports[^1]);
    }

    [Theory]
    [InlineData(0, 1, 1, "No files renamed. 1 skipped, because Cove has more than one record for it.")]
    [InlineData(0, 3, 1,
        "No files renamed, 3 skipped. 1 of the skipped files has more than one record in Cove.")]
    [InlineData(4, 2, 2,
        "4 files renamed, 2 skipped. 2 of the skipped files have more than one record in Cove.")]
    public void AnEndingWithContestedFiles_SaysWhyTheyWereSkipped(
        int renamed, int skipped, int contested, string expected)
        => Assert.Equal(
            expected,
            RenameRunner.SelectionEnding(new RenameRunner.RunTally(renamed, skipped, 0, contested, null)));
}
