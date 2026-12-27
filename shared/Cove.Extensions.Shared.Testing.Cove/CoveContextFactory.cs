using System.Data.Common;
using Cove.Core.Auth;
using Cove.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Cove.Extensions.Shared.Testing;

/// <summary>Real <c>CoveContext</c>s over an in-memory SQLite database.</summary>
/// <remarks>
/// EF's in-memory provider does not enforce the unique index on <c>(ParentFolderId, Basename)</c> and
/// ignores transactions, so a collision or a rollback test would pass on it for no reason.
/// </remarks>
public static class CoveContextFactory
{
    // Building the tables takes far longer than copying them, so they are built once.
    private static readonly Lazy<SqliteConnection> BuiltTables = new(BuildTables);

    /// <summary>A context over a new database. Disposing the context drops the database.</summary>
    public static async Task<DbContext> CreateSqliteContextAsync(IInterceptor? interceptor = null)
    {
        var connection = CreateConnection();
        await connection.OpenAsync();
        CreateTables(connection);
        return NewContext(connection, interceptor: interceptor, contextOwnsConnection: true);
    }

    /// <summary>A context over a database with no tables, for a test of a statement that creates them.</summary>
    public static DbContext CreateSqliteContextWithoutSchema()
    {
        var connection = CreateConnection();
        connection.Open();
        return NewContext(connection, contextOwnsConnection: true);
    }

    /// <summary>
    /// A second context over the database of <paramref name="db"/>. The two share one connection, so they must
    /// not be used at the same time.
    /// </summary>
    public static DbContext NewContextBeside(DbContext db, IInterceptor? interceptor = null)
        => NewContext(db.Database.GetDbConnection(), interceptor: interceptor);

    public static DbContext NewContext(
        DbConnection connection,
        ICurrentPrincipalAccessor? principalAccessor = null,
        IInterceptor? interceptor = null,
        bool contextOwnsConnection = false)
    {
        var options = new DbContextOptionsBuilder<CoveContext>();
        options.UseCoveSqlite(connection, contextOwnsConnection);
        if (interceptor is not null)
        {
            options.AddInterceptors(interceptor);
        }

        return new CoveContext(options.Options, principalAccessor);
    }

    public static DbContextOptionsBuilder UseCoveSqlite(
        this DbContextOptionsBuilder options, DbConnection connection, bool contextOwnsConnection = false)
        => options
            .UseSqlite(connection, contextOwnsConnection)
            // As Cove does it. EF's default key ignores CoveContext.ModelGeneration, so the first context of the
            // run would fix the model, and a data extension registered later would have no tables in it.
            .ReplaceService<IModelCacheKeyFactory, CoveModelCacheKeyFactory>();

    /// <summary>Copies Cove's tables into an open, empty database.</summary>
    /// <remarks>
    /// The tables are built once in a run, so register a data extension with <c>CoveContext</c> before the
    /// first database.
    /// </remarks>
    public static void CreateTables(SqliteConnection connection)
    {
        lock (BuiltTables)
        {
            BuiltTables.Value.BackupDatabase(connection);
        }
    }

    /// <summary>
    /// Cove's check constraints call PostgreSQL's <c>num_nonnulls</c>, which SQLite lacks. Registered on the
    /// closed connection, it applies once the connection opens.
    /// </summary>
    public static SqliteConnection CreateConnection(string connectionString = "Data Source=:memory:")
    {
        var connection = new SqliteConnection(connectionString);
        connection.CreateFunction(
            "num_nonnulls",
            (object?[] args) => args.Count(arg => arg is not null and not DBNull),
            isDeterministic: true);
        return connection;
    }

    private static SqliteConnection BuildTables()
    {
        var connection = CreateConnection();
        connection.Open();
        using var db = NewContext(connection);
        db.Database.EnsureCreated();
        return connection;
    }
}
