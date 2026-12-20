using Microsoft.EntityFrameworkCore;
using WhisparrSync.Connection;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Connection;

// An install from before the move to whisparrsync_connection still holds whisparrsync_credentials,
// with an API key in it that nothing reads. The shipped migration list has to remove it, and has to
// run cleanly on a database that never had it.
public sealed class RetiredCredentialTableTests
{
    private const string RetiredTable = "whisparrsync_credentials";

    // The retired table as the earlier migration created it, transcribed rather than derived: no
    // shipped code names it any more.
    private const string RetiredTableSql =
        """
        CREATE TABLE whisparrsync_credentials (
            generation           TEXT   NOT NULL,
            api_key              TEXT   NOT NULL,
            address              TEXT   NOT NULL DEFAULT '',
            updated_at_utc_ticks BIGINT NOT NULL,
            PRIMARY KEY (generation)
        );
        INSERT INTO whisparrsync_credentials VALUES ('v3', 'old-key', 'http://old:6969', 0);
        """;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheMigrationsLeaveNoRetiredTableAndKeepTheConnection(bool hadRetiredTable)
    {
        using var tables = new ExtensionTables().Holding("http://whisparr:6969", "current-key");
        if (hadRetiredTable)
        {
            Execute(tables, RetiredTableSql);
        }

        ApplyShippedMigrations(tables);

        Assert.False(HasTable(tables, RetiredTable));
        Assert.Equal(
            new WhisparrStoredConnection("http://whisparr:6969", "current-key"),
            tables.StoredConnection());
    }

    // Every migration the extension declares, in order, as the host applies the ones it has no
    // receipt for.
    private static void ApplyShippedMigrations(ExtensionTables tables)
    {
        foreach (var migration in WhisparrSyncFixture.Create().GetMigrations())
        {
            Execute(tables, migration.UpSql);
        }
    }

    private static void Execute(ExtensionTables tables, string sql)
    {
        using var context = tables.NewContext();
        context.Database.ExecuteSqlRaw(sql);
    }

    private static bool HasTable(ExtensionTables tables, string name)
    {
        using var context = tables.NewContext();
        return context.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = {name}")
            .Single() > 0;
    }
}
