using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using WhisparrSync.Connection;
using WhisparrSync.Monitoring;

namespace WhisparrSync.Tests.TestSupport;

// The tables this extension owns, created by the shipped
// migrations and mapped by the shipped model over an in-memory SQLite database. A case hands the
// shipped ports to the code under test and reads what they stored off the table, so no rule of
// theirs is restated here.
//
// Each context opens a connection of its own to one named in-memory database, so ports used from
// parallel requests share no connection. The connection held here keeps that database alive, because
// an in-memory database is discarded when its last connection closes.
internal sealed class ExtensionTables : IDisposable
{
    private readonly string _database =
        $"Data Source=whisparrsync-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";

    private readonly SqliteConnection _keptOpen;

    public ExtensionTables()
    {
        _keptOpen = new SqliteConnection(_database);
        _keptOpen.Open();
        using var context = NewContext();
        context.Database.ExecuteSqlRaw(WhisparrCredentialSchema.Migration001UpSql);
        context.Database.ExecuteSqlRaw(WhisparrSecretSchema.Migration002UpSql);
        context.Database.ExecuteSqlRaw(ListedPerformerSchema.Migration003UpSql);
    }

    // A port over a context of its own, for a consumer that may be reached alongside another.
    public CredentialPort NewCredentials() => new(NewContext());

    // The row a saved connection leaves.
    public ExtensionTables Holding(string address, string apiKey)
    {
        using var context = NewContext();
        context.Set<WhisparrCredentialEntity>().Add(new WhisparrCredentialEntity
        {
            Name = WhisparrCredentialSchema.ConnectionName,
            Address = address,
            ApiKey = apiKey,
        });
        context.SaveChanges();
        return this;
    }

    public ExtensionTables HoldingSecret(string secret)
    {
        using var context = NewContext();
        context.Set<WhisparrSecretEntity>().Add(new WhisparrSecretEntity
        {
            Name = WhisparrSecretSchema.CallbackSecretName,
            Secret = secret,
        });
        context.SaveChanges();
        return this;
    }

    // What the credential row holds now, read through a context of its own so the answer is the
    // table's rather than a tracker's.
    public WhisparrStoredConnection? StoredConnection()
    {
        using var context = NewContext();
        return context.Set<WhisparrCredentialEntity>()
            .Where(row => row.Name == WhisparrCredentialSchema.ConnectionName)
            .Select(row => new WhisparrStoredConnection(row.Address, row.ApiKey))
            .SingleOrDefault();
    }

    public string? StoredSecret()
    {
        using var context = NewContext();
        return context.Set<WhisparrSecretEntity>()
            .Where(row => row.Name == WhisparrSecretSchema.CallbackSecretName)
            .Select(row => row.Secret)
            .SingleOrDefault();
    }

    public DbContext NewContext(IInterceptor? interceptor = null)
    {
        var options = new DbContextOptionsBuilder<TablesContext>().UseSqlite(_database);
        if (interceptor is not null)
        {
            options.AddInterceptors(interceptor);
        }

        return new TablesContext(options.Options);
    }

    public void Dispose() => _keptOpen.Dispose();

    private sealed class TablesContext(DbContextOptions<TablesContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
            => WhisparrSyncFixture.Create().ConfigureModel(modelBuilder);
    }
}
