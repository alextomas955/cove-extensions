using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Renamer.Tests.TestSupport;

// With one shared connection parallel workers fail with "database is locked". A named shared-cache database
// lets each context open its own, as in Cove. One open connection keeps the database alive, and
// busy_timeout makes a writer wait instead of fail.
internal sealed class SharedCacheSqlite : IAsyncDisposable
{
    private readonly SqliteConnection _keepAlive;

    private string ConnectionString { get; }

    private SharedCacheSqlite(SqliteConnection keepAlive, string connectionString)
    {
        _keepAlive = keepAlive;
        ConnectionString = connectionString;
    }

    private SqliteConnection OpenConnection()
    {
        var conn = CoveContextFactory.CreateConnection(ConnectionString);
        conn.Open();
        using (var pragma = conn.CreateCommand())
        {
            pragma.CommandText = "PRAGMA busy_timeout = 5000;";
            pragma.ExecuteNonQuery();
        }
        return conn;
    }

    public DbContext NewContext() => CoveContextFactory.NewContext(OpenConnection(), contextOwnsConnection: true);

    public DbContext NewContext(IInterceptor interceptor) =>
        CoveContextFactory.NewContext(OpenConnection(), interceptor: interceptor, contextOwnsConnection: true);

    public static async Task<SharedCacheSqlite> CreateAsync()
    {
        string name = "renamer-concurrency-" + Guid.NewGuid().ToString("N");
        string cs = $"Data Source={name};Mode=Memory;Cache=Shared";

        var keepAlive = CoveContextFactory.CreateConnection(cs);
        await keepAlive.OpenAsync();
        CoveContextFactory.CreateTables(keepAlive);

        return new SharedCacheSqlite(keepAlive, cs);
    }

    public async ValueTask DisposeAsync() => await _keepAlive.DisposeAsync();
}
