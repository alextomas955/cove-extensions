using Cove.Core.Auth;
using Cove.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Cove.Extensions.Shared.Testing;

/// <summary>
/// Stands up a real <c>CoveContext</c> over SQLite-in-memory and returns it as
/// <see cref="DbContext"/>, the type the host supplies at runtime.
///
/// What callers depend on is the configuration, not the type: Cove's EF model, including the
/// <c>(ParentFolderId, Basename)</c> unique index, and Cove's <c>SaveChangesAsync</c> overrides,
/// which derive every touched file's <c>Path</c>. Neither is reproducible from <c>Cove.Core</c>.
///
/// Relational SQLite rather than EF-InMemory: the EF-InMemory provider does not enforce that unique
/// index and treats transactions as a silent no-op, so a test asserting collision-on-save or rollback
/// would false-green on it.
/// </summary>
internal static class CoveContextFactory
{
    /// <summary>
    /// Opens an in-memory SQLite connection and builds a <see cref="CoveContext"/> over it, then calls
    /// <c>EnsureCreatedAsync()</c> so the relational schema - including the <c>(ParentFolderId, Basename)</c>
    /// unique index and real transaction support - is materialized. A null principal accessor is fine in
    /// the save path, and is the default.
    ///
    /// The open connection is what keeps the in-memory database alive for the context's lifetime, so the
    /// caller owns both returned disposables and must dispose them:
    /// <code>await db.DisposeAsync(); await conn.DisposeAsync();</code>
    ///
    /// Pass <paramref name="principalAccessor"/> to build a context that really ENFORCES Cove's
    /// per-principal authorization query filters. A null accessor bypasses them, so a test whose
    /// subject is the elevation must supply a real one and set an under-privileged principal on it.
    /// </summary>
    public static async Task<(DbContext db, SqliteConnection conn)> CreateSqliteContextAsync(
        ICurrentPrincipalAccessor? principalAccessor = null)
    {
        var (db, connection) = CreateSqliteContextWithoutSchema(principalAccessor);
        await db.Database.EnsureCreatedAsync();
        return (db, connection);
    }

    /// <summary>
    /// The same context over the same in-memory SQLite connection, but with no schema materialized -
    /// the database is genuinely empty. For a test whose subject is a schema-creating statement: a
    /// context that already carries every table cannot tell a statement that creates one from a
    /// statement that does nothing.
    ///
    /// The caller owns both returned disposables, exactly as with <see cref="CreateSqliteContextAsync"/>.
    /// </summary>
    public static (DbContext db, SqliteConnection conn) CreateSqliteContextWithoutSchema(
        ICurrentPrincipalAccessor? principalAccessor = null)
    {
        var connection = CreateConnection();
        connection.Open();

        var options = new DbContextOptionsBuilder<CoveContext>()
            .UseSqlite(connection)
            // Production's own cache-key factory, from Cove.Data's AddCoveData. EF's default key ignores
            // CoveContext.ModelGeneration, so whichever context is built first in the process pins the
            // model for every context after it, and a data extension registered later has its entity
            // types missing from a model that is never rebuilt. The failure is a "cannot create a DbSet
            // for X" that depends on test order. Keyed on the generation, a registration rebuilds.
            .ReplaceService<IModelCacheKeyFactory, CoveModelCacheKeyFactory>()
            .Options;

        return (new CoveContext(options, principalAccessor), connection);
    }

    /// <summary>
    /// A closed SQLite connection that can carry Cove's schema. Cove's check constraints call
    /// PostgreSQL's <c>num_nonnulls</c>, which SQLite lacks, so <c>EnsureCreated</c> fails on a plain
    /// connection. The function is registered before the connection opens and applies once it does.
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
}
