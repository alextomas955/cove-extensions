using System.Text.Json;
using Cove.Core.Auth;
using Cove.Core.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Renamer.Contracts;
using Renamer.Jobs;
using Renamer.Options;
using Renamer.Tests.TestSupport;
using static Renamer.Tests.TestSupport.HttpResultUnwrap;

namespace Renamer.Tests.Api;

public sealed class LibraryRenameSummaryTests
{
    private const string RunId = "run-under-test";

    private static readonly string? OwnerKey = JobOwner.FromPrincipal(VideoReader.Current)?.Key;

    private const int SummaryNotStoredEvent = 1075;

    // Without the filename fallback an untitled video lacks its required title and is skipped.
    private static Task<(RenamerHost Ext, FakeStore Store)> NewExtensionAsync(
        DbContext db, ILogger<Renamer>? log = null)
        => ExtensionHarness.CreateWithScopedContextsAsync(
            () => CoveContextFactory.NewContextBeside(db),
            new RenamerOptions { FilenameTemplate = "$title", FilenameAsTitle = false },
            authorization: new RecordingAuthorizationService(),
            log: log);

    private static LibraryRenameSummaryView ViewOf(IResult result) =>
        Assert.IsType<LibraryRenameSummaryView>(Assert.IsType<IValueHttpResult>(Unwrap(result), exactMatch: false).Value);

    private static FakePrincipalAccessor VideoReader => FakePrincipalAccessor.WithPermissions(Permissions.VideosRead);

    private static Task StoreAsync(FakeStore store, LibraryRenameSummary summary) =>
        store.SetAsync(
            RunSummaryStore.LibraryRenameKey,
            JsonSerializer.Serialize(summary, JsonSerializerOptions.Web));

    private static async Task SeedThreeVideosAsync(DbContext db, TempDir dir)
    {
        string folder = dir.Root.Replace('\\', '/');
        (string Basename, string Title)[] videos = [("raw.mkv", "Alpha"), ("untitled.mkv", ""), ("Beta.mkv", "Beta")];
        await ExecutorTestSeed.SeedVideosAsync(db, videos.Length, i => (folder, videos[i].Basename, videos[i].Title));
        foreach (var (basename, _) in videos)
        {
            File.WriteAllText(Path.Combine(dir.Root, basename), "video-bytes");
        }
    }

    private static Task RunLibraryAsync(RenamerHost ext, FakeJobProgress? progress = null) =>
        ext.RunRenamerLibraryJobAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosWrite).Current,
            [RenamerFileKind.Video], progress ?? new FakeJobProgress(), default, runId: RunId, ownerKey: OwnerKey);

    [Fact]
    public async Task AWholeLibraryRun_ReportsWhatItRenamed_AndWhatThePlannerSkipped()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        await SeedThreeVideosAsync(db, dir);
        var (ext, _) = await NewExtensionAsync(db);
        var progress = new FakeJobProgress();
        await RunLibraryAsync(ext, progress);

        var view = ViewOf(await ext.LibraryRenameResultAsync(RunId, VideoReader, default));

        // Beta.mkv already has its name, so no count holds it.
        Assert.Equal(1, view.Renamed);
        Assert.Equal(1, view.Skipped);
        Assert.Equal(0, view.Failed);
        Assert.Empty(view.StoppedForSpace);
        Assert.Equal([RenamerFileKind.Video], view.Kinds);
        Assert.Equal((1d, "Library rename finished. 1 file renamed, 1 skipped."), progress.Reports[^1]);
    }

    [Fact]
    public async Task ARunThatCompletedAfterTheCallers_ReadsAsNotFound_NotAsTheCallersCounts()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (ext, store) = await NewExtensionAsync(db);
        await StoreAsync(store, new LibraryRenameSummary(
            LibraryRenameSummary.CurrentSchemaVersion, "a-later-run", OwnerKey, 0,
            [new LibraryRenameKindTally(RenamerFileKind.Video, 9, 0, 0, StoppedForSpace: false)]));

        Assert.Equal(404, StatusOf(await ext.LibraryRenameResultAsync(RunId, VideoReader, default)));
    }

    [Fact]
    public async Task ASummaryThatCannotBeStored_LeavesTheRunCompleted_AndLogsOnce()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        await SeedThreeVideosAsync(db, dir);
        var log = new CapturingLogger<Renamer>();
        var (ext, store) = await NewExtensionAsync(db, log);
        store.Writing = key => key == RunSummaryStore.LibraryRenameKey
            ? throw new InvalidOperationException("the summary write failed")
            : Task.CompletedTask;

        await RunLibraryAsync(ext);

        Assert.True(File.Exists(Path.Combine(dir.Root, "Alpha.mkv")), "the rename did not happen");
        Assert.Single(log.Entries, e => e.EventId == SummaryNotStoredEvent && e.Error is InvalidOperationException);
        Assert.Equal(404, StatusOf(await ext.LibraryRenameResultAsync(RunId, VideoReader, default)));
    }

    [Fact]
    public async Task TheReadback_SumsOnlyTheKindsTheCallerMayRead()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (ext, store) = await NewExtensionAsync(db);
        await StoreAsync(store, new LibraryRenameSummary(
            LibraryRenameSummary.CurrentSchemaVersion,
            RunId,
            OwnerKey,
            42,
            [
                new LibraryRenameKindTally(RenamerFileKind.Video, 5, 2, 1, StoppedForSpace: true),
                new LibraryRenameKindTally(RenamerFileKind.Image, 30, 7, 0, StoppedForSpace: false),
            ]));

        var videoOnly = ViewOf(await ext.LibraryRenameResultAsync(RunId, VideoReader, default));
        Assert.Equal((5, 2, 1), (videoOnly.Renamed, videoOnly.Skipped, videoOnly.Failed));
        Assert.Equal([RenamerFileKind.Video], videoOnly.StoppedForSpace);
        Assert.Equal([RenamerFileKind.Video], videoOnly.Kinds);

        var both = ViewOf(await ext.LibraryRenameResultAsync(
            RunId, FakePrincipalAccessor.WithPermissions(Permissions.VideosRead, Permissions.ImagesRead), default));
        Assert.Equal((35, 9, 1), (both.Renamed, both.Skipped, both.Failed));
        Assert.Equal(42, both.CompletedAtUtcTicks);
    }

    [Fact]
    public async Task NoRunYet_AnUnreadableBlob_AndAnUnknownSchema_AllRead_AsNotFound()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (ext, store) = await NewExtensionAsync(db);

        Assert.Equal(404, StatusOf(await ext.LibraryRenameResultAsync(RunId, VideoReader, default)));

        await store.SetAsync(RunSummaryStore.LibraryRenameKey, "{not json");
        Assert.Equal(404, StatusOf(await ext.LibraryRenameResultAsync(RunId, VideoReader, default)));

        await StoreAsync(store, new LibraryRenameSummary(99, RunId, OwnerKey, 0, []));
        Assert.Equal(404, StatusOf(await ext.LibraryRenameResultAsync(RunId, VideoReader, default)));
    }

    [Fact]
    public async Task ARunStartedByAnotherPrincipal_ReadsAsNotFound()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (ext, store) = await NewExtensionAsync(db);
        await StoreAsync(store, new LibraryRenameSummary(
            LibraryRenameSummary.CurrentSchemaVersion, RunId, "user:999", 0,
            [new LibraryRenameKindTally(RenamerFileKind.Video, 9, 0, 0, StoppedForSpace: false)]));

        Assert.Equal(404, StatusOf(await ext.LibraryRenameResultAsync(RunId, VideoReader, default)));
    }
}
