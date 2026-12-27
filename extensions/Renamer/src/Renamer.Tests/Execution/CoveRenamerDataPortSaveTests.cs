using System.Data.Common;
using Cove.Core.Entities;
using Cove.Data;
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
        var (db, conn) = await CoveContextFactory.CreateSqliteContextAsync();
        try
        {
            static void Refuse(object? sender, SavingChangesEventArgs e) => throw new DbUpdateException("forced");

            db.SavingChanges += Refuse;
            await Assert.ThrowsAsync<DbUpdateException>(
                () => new CoveRenamerDataPort(db).GetOrCreateFolderIdAsync("media/refused"));
            db.SavingChanges -= Refuse;

            await db.SaveChangesAsync();

            Assert.False(await db.Set<Folder>().AnyAsync(f => f.Path == "media/refused"));
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
        }
    }

    [Fact]
    public async Task AReadThatFailsBeforeTheSave_LeavesNoChangeForTheNextSave()
    {
        var connection = CoveContextFactory.CreateConnection();
        await connection.OpenAsync();
        try
        {
            var titleRead = new FailingRead("\"videos\"");
            await using var db = new CoveContext(
                new DbContextOptionsBuilder<CoveContext>().UseSqlite(connection).AddInterceptors(titleRead).Options,
                principalAccessor: null);
            await db.Database.EnsureCreatedAsync();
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
        finally
        {
            await connection.DisposeAsync();
        }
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
