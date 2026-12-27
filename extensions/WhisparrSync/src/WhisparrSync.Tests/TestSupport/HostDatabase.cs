using System.Data.Common;
using Cove.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>Cove's database with this extension's tables in it, one for each host.</summary>
/// <remarks>
/// Named, so that each context opens a connection of its own to it and parallel requests share none.
/// The database is discarded when its last connection closes, so a host keeps one open.
/// </remarks>
internal static class HostDatabase
{
    // Building the tables is most of what a host costs, so they are built once and copied.
    private static readonly Lazy<SqliteConnection> Built = new(Build);

    public static SqliteConnection Create()
    {
        var connection = Open();
        lock (Built)
        {
            Built.Value.BackupDatabase(connection);
        }

        return connection;
    }

    public static DbContextOptionsBuilder UseHostDatabase(
        this DbContextOptionsBuilder options, string connectionString)
        => options
            .UseSqlite(CoveContextFactory.CreateConnection(connectionString), contextOwnsConnection: true)
            .AddInterceptors(new ComparesCase(), new AnswersLater())
            .ReplaceService<IModelCacheKeyFactory, CoveModelCacheKeyFactory>();

    public static DbContextOptionsBuilder<CoveContext> UseHostDatabase(
        this DbContextOptionsBuilder<CoveContext> options, string connectionString)
    {
        UseHostDatabase((DbContextOptionsBuilder)options, connectionString);
        return options;
    }

    // The extension's own tables come from the statements it ships, so a table its model names and no
    // statement creates is missing here as it would be in Cove.
    private static SqliteConnection Build()
    {
        var connection = Open();
        using var db = new CoveContext(
            new DbContextOptionsBuilder<CoveContext>().UseHostDatabase(connection.ConnectionString).Options);
        db.Database.EnsureCreated();
        foreach (var table in db.Model.GetEntityTypes()
            .Where(type => type.ClrType.Assembly == typeof(global::WhisparrSync.WhisparrSync).Assembly)
            .Select(type => type.GetTableName()))
        {
            Execute(connection, $"DROP TABLE \"{table}\"");
        }

        foreach (var migration in WhisparrSyncFixture.Create().GetMigrations())
        {
            Execute(connection, migration.UpSql);
        }

        return connection;
    }

    private static SqliteConnection Open()
    {
        var connection = CoveContextFactory.CreateConnection(
            $"Data Source=whisparrsync-{Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False");
        connection.Open();
        return connection;
    }

    // Makes LIKE compare letter case, as Cove's own database does. SQLite does not on its own.
    private sealed class ComparesCase : DbConnectionInterceptor
    {
        private const string Setting = "PRAGMA case_sensitive_like = ON";

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
        {
            using var command = connection.CreateCommand();
            command.CommandText = Setting;
            command.ExecuteNonQuery();
        }

        public override async Task ConnectionOpenedAsync(
            DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = Setting;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    // SQLite answers before it gives the thread back, and Cove's own database does not. Without this, two
    // reads started at once over one context would run one after the other here and fail in Cove.
    private sealed class AnswersLater : DbCommandInterceptor
    {
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            return result;
        }
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
