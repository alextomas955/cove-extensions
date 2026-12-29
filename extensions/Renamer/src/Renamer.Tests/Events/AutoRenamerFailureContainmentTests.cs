using System.Data.Common;
using Cove.Core.Events;
using Cove.Plugins;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Events;

public sealed class AutoRenamerFailureContainmentTests
{
    private const int AutoRenamerErrorEventId = 1022;

    [Fact]
    public async Task InnerPathThrows_HandlerCatches_LogsOnce_DoesNotPropagateToHost()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var log = new CapturingLogger<Renamer>();
        var (ext, store) = await ExtensionHarness.CreateWithScopedContextsAsync(
            () => CoveContextFactory.NewContextBeside(db), new RenamerOptions(), log: log);
        store.Reading = _ => throw new InvalidOperationException("store unavailable");
        log.Entries.Clear();

        // Cove would log the exception without naming the item, so the handler logs it and swallows it.
        var thrown = await Record.ExceptionAsync(
            () => ext.OnEventAsync(new ExtensionEvent("video.updated", "video", 1)));
        Assert.Null(thrown);

        var entry = Assert.Single(log.Entries);
        Assert.Equal((LogLevel.Error, AutoRenamerErrorEventId), (entry.Level, entry.EventId));
        Assert.Equal("store unavailable", entry.Error?.Message);
    }

    [Fact]
    public async Task AFileThatCouldNotBeMoved_IsLoggedWithItsReason()
    {
        using var dir = new TempDir();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        string folder = dir.Root.Replace('\\', '/');
        var (_, videoId, _) = await ExecutorTestSeed.SeedVideoAsync(db, folder, "raw.mkv", "My Film");
        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");
        // No row names these, so only the rename itself finds the names taken.
        File.WriteAllText(Path.Combine(dir.Root, "My Film.mkv"), "other");
        File.WriteAllText(Path.Combine(dir.Root, "My Film (copy).mkv"), "other");

        var log = new CapturingLogger<Renamer>();
        var (ext, _) = await ExtensionHarness.CreateWithScopedContextsAsync(
            () => CoveContextFactory.NewContextBeside(db),
            new RenamerOptions
            {
                AutoRenamerOnUpdate = true,
                FilenameTemplate = "$title",
                DuplicateSuffixFormat = " (copy)",
            },
            log: log);
        log.Entries.Clear();

        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));

        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("SkipCollision", entry.Message);
        Assert.Contains("no free target name", entry.Message);
    }

    // The first command after the batch opens, when the hook already waits for the event of its own save.
    private sealed class CancelAfterBatchOpens(CancellationTokenSource cts) : DbCommandInterceptor
    {
        private bool _opened;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (_opened)
            {
                cts.Cancel();
            }

            if (command.CommandText.Contains("INSERT INTO \"renamer_revert_batches\"", StringComparison.Ordinal))
            {
                _opened = true;
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [Fact]
    public async Task CancelledMidRename_Rethrows_LogsNoFailure_AndTheNextEditIsHonoured()
    {
        using var dir = new TempDir();
        using var cts = new CancellationTokenSource();
        await using var db = await CoveContextFactory.CreateSqliteContextAsync(new CancelAfterBatchOpens(cts));

        string folderPath = dir.Root.Replace('\\', '/');
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, folderPath, "raw.mkv", "My Film");
        File.WriteAllText(Path.Combine(dir.Root, "raw.mkv"), "bytes");

        var log = new CapturingLogger<Renamer>();
        var services = new ServiceCollection()
            .AddExtensionScopes()
            .AddSingleton(db)
            .AddSingleton<IEventBus>(new CapturingEventBus())
            .AddCapturedLog(log);
        var (ext, _) = await ExtensionHarness.CreateOverAsync(
            services,
            new RenamerOptions { AutoRenamerOnUpdate = true, FilenameTemplate = "$title" });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId), cts.Token));

        Assert.True(cts.IsCancellationRequested);
        Assert.True(File.Exists(Path.Combine(dir.Root, "raw.mkv")));
        Assert.DoesNotContain(log.Entries, e => e.EventId == AutoRenamerErrorEventId);

        // A mark left behind would swallow this edit as the hook's own save.
        await ext.OnEventAsync(new ExtensionEvent("video.updated", "video", videoId));

        Assert.True(File.Exists(Path.Combine(dir.Root, "My Film.mkv")),
            "the edit after a cancelled run was swallowed - the cancelled run left its claim behind");
        var (basename, _) = await ExecutorTestSeed.ReadFileAsync(db, fileId);
        Assert.Equal("My Film.mkv", basename);
    }
}
