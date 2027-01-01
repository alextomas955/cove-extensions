using System.Data.Common;
using Cove.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Renamer.Execution;
using Renamer.Planner;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Execution;

public sealed class CoveRenamerDataPortSaveTests
{
    [Fact]
    public async Task AFolderTheDatabaseRefused_IsNotSentAgainByTheNextSave()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        static void Refuse(object? sender, SavingChangesEventArgs e) => throw new DbUpdateException("forced");

        db.SavingChanges += Refuse;
        await Assert.ThrowsAsync<DbUpdateException>(
            () => new CoveRenamerDataPort(db).GetOrCreateFolderIdAsync("media/refused"));
        db.SavingChanges -= Refuse;

        await db.SaveChangesAsync();

        Assert.False(await db.Set<Folder>().AnyAsync(f => f.Path == "media/refused"));
    }

    [Fact]
    public async Task AReadThatFailsBeforeTheSave_LeavesNoChangeForTheNextSave()
    {
        var titleRead = new FailingRead("\"videos\"");
        await using var db = await CoveContextFactory.CreateSqliteContextAsync(titleRead);
        var (_, videoId, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, "media", "raw.mkv", "");
        db.ChangeTracker.Clear();

        titleRead.Armed = true;
        await Assert.ThrowsAsync<TimeoutException>(() => new CoveRenamerDataPort(db).ApplyAndSaveAsync(
            new RenamerFileMutation(
                fileId, "new.mkv", null, EntityTitle: new RenamerEntityTitleWrite(RenamerFileKind.Video, videoId, "raw"))));
        titleRead.Armed = false;

        await db.SaveChangesAsync();

        Assert.Equal("raw.mkv", (await ExecutorTestSeed.ReadFileAsync(db, fileId)).basename);
    }

    // Cove commits the file first and then reads and saves the counts of its video.
    [Theory]
    [InlineData(typeof(DbUpdateConcurrencyException))]
    [InlineData(typeof(TimeoutException))]
    public async Task ASaveThatFailsAfterTheNameIsStored_AnswersTheNewPath(Type failure)
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (_, _, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, "media", "raw.mkv", "");
        db.ChangeTracker.Clear();
        void Refuse(object? sender, SavedChangesEventArgs e) => throw (Exception)Activator.CreateInstance(failure)!;

        db.SavedChanges += Refuse;
        string path = await new CoveRenamerDataPort(db).ApplyAndSaveAsync(new RenamerFileMutation(fileId, "new.mkv", null));
        db.SavedChanges -= Refuse;

        Assert.Equal("media/new.mkv", path);
        Assert.Equal("new.mkv", (await ExecutorTestSeed.ReadFileAsync(db, fileId)).basename);
    }

    [Fact]
    public async Task ASaveThatFailsBeforeTheNameIsStored_Throws()
    {
        await using var db = await CoveContextFactory.CreateSqliteContextAsync();
        var (_, _, fileId) = await ExecutorTestSeed.SeedVideoAsync(db, "media", "raw.mkv", "");
        db.ChangeTracker.Clear();
        static void Refuse(object? sender, SavingChangesEventArgs e) => throw new DbUpdateConcurrencyException("forced");

        db.SavingChanges += Refuse;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => new CoveRenamerDataPort(db).ApplyAndSaveAsync(new RenamerFileMutation(fileId, "new.mkv", null)));
        db.SavingChanges -= Refuse;

        Assert.Equal("raw.mkv", (await ExecutorTestSeed.ReadFileAsync(db, fileId)).basename);
    }

    private sealed class FailingRead(string table) : DbCommandInterceptor
    {
        public bool Armed { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
            => Armed && command.CommandText.Contains($"FROM {table}", StringComparison.OrdinalIgnoreCase)
                ? throw new TimeoutException("forced read failure")
                : ValueTask.FromResult(result);
    }
}
