using System.Data.Common;
using Cove.Core.Auth;
using Cove.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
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
    /// A context over its own in-memory SQLite database, with the relational schema in place - including
    /// the <c>(ParentFolderId, Basename)</c> unique index and real transaction support. The context owns
    /// the open connection that keeps the database alive, so disposing it drops the database.
    /// </summary>
    public static async Task<DbContext> CreateSqliteContextAsync(IInterceptor? interceptor = null)
    {
        var db = CreateSqliteContextWithoutSchema(interceptor);
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    /// <summary>
    /// The same context, but with no schema materialized - the database is genuinely empty. For a test
    /// whose subject is a schema-creating statement: a context that already carries every table cannot
    /// tell a statement that creates one from a statement that does nothing.
    /// </summary>
    public static DbContext CreateSqliteContextWithoutSchema(IInterceptor? interceptor = null)
    {
        var connection = CreateConnection();
        connection.Open();
        return NewContext(connection, interceptor: interceptor, contextOwnsConnection: true);
    }

    /// <summary>
    /// A second context over the database of <paramref name="db"/>, which must outlive it. The two share
    /// one connection, so they must not be used at the same time.
    /// </summary>
    public static DbContext NewContextBeside(DbContext db, IInterceptor? interceptor = null)
        => NewContext(db.Database.GetDbConnection(), interceptor: interceptor);

    /// <summary>
    /// A context over <paramref name="connection"/>. A null principal accessor is fine in the save path.
    /// Pass one to give Cove's own context the principal it consults.
    /// </summary>
    public static DbContext NewContext(
        DbConnection connection,
        ICurrentPrincipalAccessor? principalAccessor = null,
        IInterceptor? interceptor = null,
        bool contextOwnsConnection = false)
    {
        var options = new DbContextOptionsBuilder<CoveContext>()
            .UseSqlite(connection, contextOwnsConnection)
            // Production's own cache-key factory, from Cove.Data's AddCoveData. EF's default key ignores
            // CoveContext.ModelGeneration, so whichever context is built first in the process pins the
            // model for every context after it, and a data extension registered later has its entity
            // types missing from a model that is never rebuilt. The failure is a "cannot create a DbSet
            // for X" that depends on test order. Keyed on the generation, a registration rebuilds.
            .ReplaceService<IModelCacheKeyFactory, CoveModelCacheKeyFactory>();
        if (interceptor is not null)
        {
            options.AddInterceptors(interceptor);
        }

        return new CoveContext(options.Options, principalAccessor);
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
