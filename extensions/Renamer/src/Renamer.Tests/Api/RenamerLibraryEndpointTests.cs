using Cove.Core.Auth;
using Cove.Core.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Renamer.Contracts;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Tests.TestSupport;
using static Renamer.Tests.TestSupport.HttpResultUnwrap;

namespace Renamer.Tests.Api;

[Collection(SubstDriveScope.CollectionName)]
public sealed class RenamerLibraryEndpointTests
{
    private static async Task<RenamerHost> NewExtensionAsync(
        DbContext db, RenamerOptions? options = null, string[]? libraryPaths = null,
        IAuthorizationService? authorization = null)
    {
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            () => CoveContextFactory.NewContextBeside(db),
            options ?? new RenamerOptions { FilenameTemplate = "$title" },
            libraryPaths,
            authorization: authorization ?? new RecordingAuthorizationService());
        return ext;
    }

    private static CovePrincipal Caller(params string[] permissions)
        => FakePrincipalAccessor.WithPermissions(permissions).Current!;

    // Each file gets a folder of its own, because Folder.Path is unique.
    private static async Task<(int VideoFileId, int ImageFileId)> SeedVideoAndImageAsync(DbContext db, TempDir dir)
    {
        string videoFolder = Path.Combine(dir.Root, "videos").Replace('\\', '/');
        string imageFolder = Path.Combine(dir.Root, "images").Replace('\\', '/');
        Directory.CreateDirectory(Path.Combine(dir.Root, "videos"));
        Directory.CreateDirectory(Path.Combine(dir.Root, "images"));
        var (_, _, videoFileId) = await ExecutorTestSeed.SeedVideoAsync(db, videoFolder, "raw.mkv", "Film");
        var (_, _, imageFileId) = await ExecutorTestSeed.SeedImageAsync(db, imageFolder, "raw.jpg", "Pic");
        File.WriteAllText(Path.Combine(dir.Root, "videos", "raw.mkv"), "video-bytes");
        File.WriteAllText(Path.Combine(dir.Root, "images", "raw.jpg"), "image-bytes");
        return (videoFileId, imageFileId);
    }

    [Fact]
    public void RenamerLibraryEnqueue_WithAnyWritePermission_Returns202_EnqueuesOneExclusiveJob_AndReturnsARunId()
    {
        var ext = RenamerFixture.CreateWithStore();
        var jobs = new RecordingJobService();

        var result = ext.RenamerLibraryEnqueue(FakePrincipalAccessor.WithPermissions(Permissions.VideosWrite), jobs);

        Assert.Equal(202, StatusOf(result));
        var enqueued = Assert.IsType<LibraryRenameEnqueued>(
            Assert.IsType<IValueHttpResult>(Unwrap(result), exactMatch: false).Value);
        Assert.Equal("job-123", enqueued.JobId);
        Assert.False(string.IsNullOrEmpty(enqueued.RunId));

        var (type, _, exclusive) = Assert.Single(jobs.Enqueued);
        Assert.Equal("ext:com.alextomas955.renamer:renamer-library", type);
        Assert.True(exclusive);
    }

    [Fact]
    public async Task RunRenamerLibraryJobAsync_VideoAndImageCandidates_OpensOneBatchPerKind_NeverACombinedBatch()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (videoFileId, imageFileId) = await SeedVideoAndImageAsync(db, dir);

        var ext = await NewExtensionAsync(db);
        var progress = new FakeJobProgress();

        await ext.RunRenamerLibraryJobAsync(
            Caller(Permissions.VideosWrite, Permissions.ImagesWrite),
            [RenamerFileKind.Video, RenamerFileKind.Image], progress, default);

        Assert.True(File.Exists(Path.Combine(dir.Root, "videos", "Film.mkv")));
        Assert.True(File.Exists(Path.Combine(dir.Root, "images", "Pic.jpg")));

        var (videoBasename, _) = await ExecutorTestSeed.ReadFileAsync(db, videoFileId);
        var (imageBasename, _) = await ExecutorTestSeed.ReadFileAsync(db, imageFileId);
        Assert.Equal("Film.mkv", videoBasename);
        Assert.Equal("Pic.jpg", imageBasename);

        // One batch for each kind, never one that holds both files.
        var batches = await db.Set<RevertBatchEntity>().AsNoTracking()
            .OrderBy(b => b.Kind).ToListAsync();
        Assert.Equal(
            [nameof(RenamerFileKind.Image), nameof(RenamerFileKind.Video)],
            batches.Select(b => b.Kind));
        Assert.All(batches, b => Assert.Equal(1, b.OriginalCount));

        var imageBatch = batches.Single(b => b.Kind == nameof(RenamerFileKind.Image));
        await using var journal = new CoveRevertJournal(db);
        var imageRow = Assert.Single(
            await journal.ReadBatchPageAsync(imageBatch.RunId, long.MaxValue, 10));
        Assert.Equal(imageFileId, imageRow.FileId);

        Assert.Equal(1d, progress.LastPercent);
    }

    [Fact]
    public async Task RunRenamerLibraryJobAsync_TwoKinds_ReportsAdvancingProgress_AndReaches1Once()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        await SeedVideoAndImageAsync(db, dir);

        var ext = await NewExtensionAsync(db);
        var progress = new FakeJobProgress();

        await ext.RunRenamerLibraryJobAsync(
            Caller(Permissions.VideosWrite, Permissions.ImagesWrite),
            [RenamerFileKind.Video, RenamerFileKind.Image], progress, default);

        var percents = progress.Reports.Select(r => r.Percent).ToList();
        Assert.NotEmpty(percents);
        for (int i = 1; i < percents.Count; i++)
        {
            Assert.True(
                percents[i] >= percents[i - 1],
                $"progress went backward at report {i}: [{string.Join(", ", percents)}]");
        }

        Assert.Equal(1d, percents[^1]);

        // Only the run's own last report may reach 1.
        Assert.Equal(1, percents.Count(p => Math.Abs(p - 1d) < 1e-9));
        var ending = Assert.Single(
            progress.Reports, r => r.Message?.Contains(" renamed", StringComparison.Ordinal) == true);
        Assert.Equal("2 files renamed.", ending.Message);
    }

    [Fact]
    public async Task RunRenamerLibraryJobAsync_FreeSpaceRefusal_FinalReportNamesIt_NotComplete()
    {
        Assert.SkipUnless(SecondVolume.IsAvailable, SecondVolume.UnavailableReason);

        using var dir = new TempDir();
        using var destination = new SecondVolume();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        await SeedVideoAndImageAsync(db, dir);

        string destRoot = destination.Root.Replace('\\', '/').TrimEnd('/');
        var options = new RenamerOptions
        {
            FilenameTemplate = "$title",
            Kinds =
            {
                [RenamerFileKind.Video] = new KindOptions { Destination = new Destination { Root = destRoot } },
            },
        };

        var ext = await NewExtensionAsync(
            db, options, libraryPaths: [dir.Root.Replace('\\', '/').TrimEnd('/'), destRoot]);
        var progress = new FakeJobProgress();

        await ext.RunRenamerLibraryJobAsync(
            Caller(Permissions.VideosWrite, Permissions.ImagesWrite),
            [RenamerFileKind.Video, RenamerFileKind.Image], progress, default, _ => 0L);

        string final = progress.Reports[^1].Message ?? string.Empty;
        Assert.Equal(
            "Stopped early: not enough free space for Videos. 1 file renamed. Cove's log names the drive.", final);
    }

    [Fact]
    public async Task RunRenamerLibraryJobAsync_KindWithZeroCandidates_OpensNoBatchForThatKind()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folderPath = dir.Root.Replace('\\', '/');
        await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw.mkv", "Film");
        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "video-bytes");

        var ext = await NewExtensionAsync(db);
        var progress = new FakeJobProgress();

        await ext.RunRenamerLibraryJobAsync(
            Caller(Permissions.VideosWrite, Permissions.ImagesWrite),
            [RenamerFileKind.Video, RenamerFileKind.Image], progress, default);

        var batch = Assert.Single(await db.Set<RevertBatchEntity>().AsNoTracking().ToListAsync());
        Assert.Equal(nameof(RenamerFileKind.Video), batch.Kind);
    }

    [Fact]
    public async Task RenamerLibraryEnqueue_WithoutImagesWrite_RunsAJobThatLeavesTheImageUntouched_ButRenamesTheVideo()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (videoFileId, imageFileId) = await SeedVideoAndImageAsync(db, dir);
        var (beforeImageName, beforeImagePath) = await ExecutorTestSeed.ReadFileAsync(db, imageFileId);

        var authz = new RecordingAuthorizationService();
        var ext = await NewExtensionAsync(db, authorization: authz);
        var jobs = new RecordingJobService();

        Assert.Equal(202, StatusOf(ext.RenamerLibraryEnqueue(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosWrite), jobs)));
        await jobs.RunTheOnlyJobAsync();

        // The check of each entity would refuse the image too. No question about an image shows that the job was
        // never given the kind.
        Assert.DoesNotContain(authz.Asked, ask => ask.EntityKind == EntityKinds.Image);

        var (videoBasename, _) = await ExecutorTestSeed.ReadFileAsync(db, videoFileId);
        Assert.Equal("Film.mkv", videoBasename);
        Assert.True(File.Exists(Path.Combine(dir.Root, "videos", "Film.mkv")));

        Assert.True(File.Exists(Path.Combine(dir.Root, "images", "raw.jpg")));
        var (afterImageName, afterImagePath) = await ExecutorTestSeed.ReadFileAsync(db, imageFileId);
        Assert.Equal(beforeImageName, afterImageName);
        Assert.Equal(beforeImagePath, afterImagePath);
    }
}
