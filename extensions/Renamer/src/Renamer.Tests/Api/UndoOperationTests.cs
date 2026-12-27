using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Events;
using Cove.Data;
using Cove.Plugins;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Renamer.Contracts;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Tests.TestSupport;
using static Cove.Extensions.Shared.Testing.HttpResultUnwrap;

namespace Renamer.Tests.Api;

public sealed class UndoOperationTests
{
    private static async Task<Renamer> NewExtensionAsync(
        SqliteConnection conn, RecordingAuthorizationService authz, RenamerOptions? options = null,
        params string[] libraryPaths)
    {
        var services = new ServiceCollection();
        services.AddScoped<DbContext>(_ =>
        {
            var contextOptions = new DbContextOptionsBuilder<CoveContext>().UseSqlite(conn).Options;
            return new CoveContext(contextOptions, principalAccessor: null);
        });
        services.AddSingleton<IEventBus>(new CapturingEventBus());
        services.AddSingleton<IAuthorizationService>(authz);
        services.AddLibraryPaths(libraryPaths);
        var provider = services.BuildServiceProvider();

        var ext = RenamerFixture.Create();
        var store = new FakeStore();
        await new OptionsStore(store, NullLogger.Instance).SaveAsync(
            options ?? new RenamerOptions { FilenameTemplate = "$title" });
        ((IStatefulExtension)ext).SetStore(store);
        await ext.InitializeAsync(provider);
        return ext;
    }

    // The caller the enqueue would have snapshotted, holding exactly the given permissions.
    private static CovePrincipal Caller(params string[] permissions)
        => FakePrincipalAccessor.WithPermissions(permissions).Current!;




    // Seeds one video and one image, each in its own folder with real bytes on disk.
    private static async Task<(int VideoId, int ImageId, int VideoFileId, int ImageFileId)> SeedVideoAndImageAsync(
        DbContext db, TempDir dir)
    {
        Directory.CreateDirectory(Path.Combine(dir.Root, "videos"));
        Directory.CreateDirectory(Path.Combine(dir.Root, "images"));
        string videoFolder = Path.Combine(dir.Root, "videos").Replace('\\', '/');
        string imageFolder = Path.Combine(dir.Root, "images").Replace('\\', '/');

        var (_, videoId, videoFileId) = await ExecutorTestSeed.SeedVideoAsync(db, videoFolder, "raw.mkv", "Film");
        var (_, imageId, imageFileId) = await ExecutorTestSeed.SeedImageAsync(db, imageFolder, "raw.jpg", "Pic");
        File.WriteAllText(Path.Combine(dir.Root, "videos", "raw.mkv"), "video-bytes");
        File.WriteAllText(Path.Combine(dir.Root, "images", "raw.jpg"), "image-bytes");
        return (videoId, imageId, videoFileId, imageFileId);
    }

    private static FakePrincipalAccessor WritesBoth =>
        FakePrincipalAccessor.WithPermissions(
            Permissions.VideosRead, Permissions.VideosWrite, Permissions.ImagesRead, Permissions.ImagesWrite);

    [Fact]
    public async Task TheSummary_IsTheOperationsTotals_AndItsEarliestTimestamp()
    {
        using var dir = new TempDir();
        var (db, conn) = await CoveContextFactory.CreateSqliteContextAsync();
        try
        {
            await SeedVideoAndImageAsync(db, dir);
            var ext = await NewExtensionAsync(conn, new RecordingAuthorizationService());

            await ext.RunRenamerLibraryJobAsync(
                Caller(Permissions.VideosWrite, Permissions.ImagesWrite),
                [RenamerFileKind.Video, RenamerFileKind.Image], new FakeJobProgress(), default);

            var read = FakePrincipalAccessor.WithPermissions(Permissions.VideosRead);
            var summary = ValueOf<LastBatchSummary>(await ext.LastBatchAsync(read, default));

            // Both kinds' files, summed - not the last kind's batch alone. A run whose kinds opened
            // batches under different operations would report only the latest kind's one file here.
            Assert.True(summary.HasBatch);
            Assert.Equal(2, summary.Count);
            Assert.Equal(2, summary.RemainingCount);
            Assert.False(summary.Consumed);

            var opened = await db.Set<RevertBatchEntity>().AsNoTracking()
                .Select(b => b.OpenedAtUtcTicks).ToListAsync();
            Assert.Equal(opened.Min(), summary.WrittenAtUtcTicks);
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
        }
    }

    [Fact]
    public async Task OneUndo_RestoresEveryKindTheRunRenamed()
    {
        using var dir = new TempDir();
        var (db, conn) = await CoveContextFactory.CreateSqliteContextAsync();
        try
        {
            var (_, _, videoFileId, imageFileId) = await SeedVideoAndImageAsync(db, dir);
            var authz = new RecordingAuthorizationService();
            var ext = await NewExtensionAsync(conn, authz);

            await ext.RunRenamerLibraryJobAsync(
                Caller(Permissions.VideosWrite, Permissions.ImagesWrite),
                [RenamerFileKind.Video, RenamerFileKind.Image], new FakeJobProgress(), default);
            Assert.True(File.Exists(Path.Combine(dir.Root, "videos", "Film.mkv")));
            Assert.True(File.Exists(Path.Combine(dir.Root, "images", "Pic.jpg")));

            var undo = ValueOf<UndoResult>(await ext.UndoAsync(WritesBoth, authz, default));

            Assert.Equal(2, undo.Undone);
            Assert.True(File.Exists(Path.Combine(dir.Root, "videos", "raw.mkv")));
            Assert.True(File.Exists(Path.Combine(dir.Root, "images", "raw.jpg")));

            var (videoBasename, _) = await ExecutorTestSeed.ReadFileAsync(db, videoFileId);
            var (imageBasename, _) = await ExecutorTestSeed.ReadFileAsync(db, imageFileId);
            Assert.Equal("raw.mkv", videoBasename);
            Assert.Equal("raw.jpg", imageBasename);
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
        }
    }

    [Fact]
    public async Task AKindThatCannotComeBackYet_LeavesItsRowsForARetry_AndTheUndoStillTerminates()
    {
        using var dir = new TempDir();
        var (db, conn) = await CoveContextFactory.CreateSqliteContextAsync();
        try
        {
            var (_, _, _, imageFileId) = await SeedVideoAndImageAsync(db, dir);
            string imageFolder = Path.Combine(dir.Root, "images").Replace('\\', '/');
            string destFolder = Path.Combine(dir.Root, "dest").Replace('\\', '/');
            Directory.CreateDirectory(Path.Combine(dir.Root, "dest"));

            // The image is routed off its own folder, so that folder can be taken away without taking
            // the renamed file with it.
            var options = new RenamerOptions
            {
                FilenameTemplate = "$title",
                PathDestinations = [new PathDestinationRule { Pattern = imageFolder, Dest = Dest.At(destFolder) }],
            };
            var authz = new RecordingAuthorizationService();
            var ext = await NewExtensionAsync(
                conn, authz, options, Path.Combine(dir.Root, "videos").Replace('\\', '/'), imageFolder, destFolder);

            await ext.RunRenamerLibraryJobAsync(
                Caller(Permissions.VideosWrite, Permissions.ImagesWrite),
                [RenamerFileKind.Video, RenamerFileKind.Image], new FakeJobProgress(), default);
            Assert.True(File.Exists(Path.Combine(dir.Root, "videos", "Film.mkv")));
            Assert.True(File.Exists(Path.Combine(dir.Root, "dest", "Pic.jpg")));

            // A missing original directory is never recreated, so the image rows stop for a reason the
            // world can clear and stay in the journal.
            Directory.Delete(Path.Combine(dir.Root, "images"), recursive: true);

            var partial = ValueOf<UndoResult>(await ext.UndoAsync(WritesBoth, authz, default));
            Assert.Equal(1, partial.Undone);
            Assert.Equal(1, partial.SkippedCount);
            Assert.True(File.Exists(Path.Combine(dir.Root, "videos", "raw.mkv")));
            Assert.True(File.Exists(Path.Combine(dir.Root, "dest", "Pic.jpg")));

            // The batch whose rows all stopped still holds them, so the batch cursor - not their
            // absence - is what ends the loop. A second undo over the same state terminates and acts
            // only on what is still outstanding.
            var again = ValueOf<UndoResult>(await ext.UndoAsync(WritesBoth, authz, default));
            Assert.Equal(0, again.Undone);
            Assert.Equal(1, again.SkippedCount);

            Directory.CreateDirectory(Path.Combine(dir.Root, "images"));
            var retry = ValueOf<UndoResult>(await ext.UndoAsync(WritesBoth, authz, default));
            Assert.Equal(1, retry.Undone);
            Assert.Equal(0, retry.SkippedCount);

            var (imageBasename, _) = await ExecutorTestSeed.ReadFileAsync(db, imageFileId);
            Assert.Equal("raw.jpg", imageBasename);
            Assert.True(File.Exists(Path.Combine(dir.Root, "images", "raw.jpg")));

            var read = FakePrincipalAccessor.WithPermissions(Permissions.VideosRead);
            Assert.True(ValueOf<LastBatchSummary>(await ext.LastBatchAsync(read, default)).Consumed);
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
        }
    }

    [Fact]
    public async Task ACallerMissingOneOfTheOperationsKinds_Undoes403_AndRestoresNothing()
    {
        using var dir = new TempDir();
        var (db, conn) = await CoveContextFactory.CreateSqliteContextAsync();
        try
        {
            await SeedVideoAndImageAsync(db, dir);
            var ext = await NewExtensionAsync(conn, new RecordingAuthorizationService());

            await ext.RunRenamerLibraryJobAsync(
                Caller(Permissions.VideosWrite, Permissions.ImagesWrite),
                [RenamerFileKind.Video, RenamerFileKind.Image], new FakeJobProgress(), default);

            var videosOnly = FakePrincipalAccessor.WithPermissions(Permissions.VideosRead, Permissions.VideosWrite);
            Assert.Equal(403, StatusOf(await ext.UndoAsync(
                videosOnly, new RecordingAuthorizationService(), default)));

            // Refusing the whole operation is the claim, so the video half must be untouched too.
            Assert.True(File.Exists(Path.Combine(dir.Root, "videos", "Film.mkv")));
            Assert.True(File.Exists(Path.Combine(dir.Root, "images", "Pic.jpg")));
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
        }
    }

    // Cove hides an unreadable item, and undo deletes the record of an item it cannot find. So a caller
    // who may write but not read must be refused before the records are touched.
    [Fact]
    public async Task ACallerWhoCannotReadTheKind_Undoes403_AndTheUndoRecordSurvives()
    {
        using var dir = new TempDir();
        var (db, conn) = await CoveContextFactory.CreateSqliteContextAsync();
        try
        {
            await SeedVideoAndImageAsync(db, dir);
            var authz = new RecordingAuthorizationService();
            var ext = await NewExtensionAsync(conn, authz);
            await ext.RunRenamerLibraryJobAsync(
                Caller(Permissions.VideosWrite), [RenamerFileKind.Video], new FakeJobProgress(), default);

            Assert.Equal(403, StatusOf(await ext.UndoAsync(
                FakePrincipalAccessor.WithPermissions(Permissions.VideosWrite), authz, default)));

            Assert.True(File.Exists(Path.Combine(dir.Root, "videos", "Film.mkv")));
            Assert.Equal(1, await db.Set<RevertRowEntity>().CountAsync());
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
        }
    }

    [Fact]
    public async Task ACallerDeniedOneEntityOfTheOperation_Undoes403_AndRestoresNothing()
    {
        using var dir = new TempDir();
        var (db, conn) = await CoveContextFactory.CreateSqliteContextAsync();
        try
        {
            var (videoId, _, _, _) = await SeedVideoAndImageAsync(db, dir);
            var authz = new RecordingAuthorizationService();
            var ext = await NewExtensionAsync(conn, authz);

            await ext.RunRenamerLibraryJobAsync(
                Caller(Permissions.VideosWrite, Permissions.ImagesWrite),
                [RenamerFileKind.Video, RenamerFileKind.Image], new FakeJobProgress(), default);

            // Denied after the rename, so the forward run journals both kinds and the refusal below is
            // the undo's own.
            authz.Denied.Add((EntityKinds.Video, videoId));

            Assert.Equal(403, StatusOf(await ext.UndoAsync(WritesBoth, authz, default)));

            // The caller holds both kinds' write permission, so a per-kind check alone would allow this
            // undo. Both halves stay renamed, and neither original path exists, so a partial restore
            // cannot read as a refusal.
            Assert.True(File.Exists(Path.Combine(dir.Root, "videos", "Film.mkv")));
            Assert.True(File.Exists(Path.Combine(dir.Root, "images", "Pic.jpg")));
            Assert.False(File.Exists(Path.Combine(dir.Root, "videos", "raw.mkv")));
            Assert.False(File.Exists(Path.Combine(dir.Root, "images", "raw.jpg")));
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
        }
    }

    [Fact]
    public async Task ACallerDeniedNothing_UndoesTheOperation_AfterAskingAboutEveryEntity()
    {
        using var dir = new TempDir();
        var (db, conn) = await CoveContextFactory.CreateSqliteContextAsync();
        try
        {
            var (videoId, imageId, _, _) = await SeedVideoAndImageAsync(db, dir);
            var authz = new RecordingAuthorizationService();
            var ext = await NewExtensionAsync(conn, authz);

            await ext.RunRenamerLibraryJobAsync(
                Caller(Permissions.VideosWrite, Permissions.ImagesWrite),
                [RenamerFileKind.Video, RenamerFileKind.Image], new FakeJobProgress(), default);

            // The forward run asks about the same entities, so only what the undo asks is recorded.
            authz.Asked.Clear();

            Assert.Equal(200, StatusOf(await ext.UndoAsync(WritesBoth, authz, default)));

            Assert.True(File.Exists(Path.Combine(dir.Root, "videos", "raw.mkv")));
            Assert.True(File.Exists(Path.Combine(dir.Root, "images", "raw.jpg")));

            Assert.Contains((Permissions.VideosRead, EntityKinds.Video, videoId), authz.Asked);
            Assert.Contains((Permissions.VideosWrite, EntityKinds.Video, videoId), authz.Asked);
            Assert.Contains((Permissions.ImagesRead, EntityKinds.Image, imageId), authz.Asked);
            Assert.Contains((Permissions.ImagesWrite, EntityKinds.Image, imageId), authz.Asked);
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
        }
    }
}
