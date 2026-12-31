using Microsoft.EntityFrameworkCore;
using Renamer.Execution;

namespace Renamer.Tests.TestSupport;

// The migrations run here as shipped, except the second. That one is PostgreSQL syntax that SQLite cannot parse, so an
// equivalent statement adds the column, and no test here covers the shipped text.
internal static class SqliteJournalSchema
{
    private const string AddOperationIdSql =
        """
        ALTER TABLE renamer_revert_batches ADD COLUMN operation_id TEXT NOT NULL DEFAULT '';
        CREATE INDEX IF NOT EXISTS ix_renamer_revert_batches_operation
            ON renamer_revert_batches (operation_id);
        """;

    public static async Task CreateAsync(DbContext db)
    {
        await db.Database.ExecuteSqlRawAsync(RevertJournalSchema.Migration001UpSql);
        await AddOperationColumnAsync(db);
        await db.Database.ExecuteSqlRawAsync(RevertJournalSchema.Migration003UpSql);
    }

    private static Task<int> AddOperationColumnAsync(DbContext db) =>
        db.Database.ExecuteSqlRawAsync(AddOperationIdSql);
}
