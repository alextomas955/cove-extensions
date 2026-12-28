using Cove.Core.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Renamer.Tests.TestSupport;

// Only the journal tables, from the shipped migrations. Every read of a library table throws.
internal sealed class JournalOnlyDatabase : IAsyncDisposable
{
    private readonly DbContext _db;

    private JournalOnlyDatabase(DbContext db) => _db = db;

    public static async Task<JournalOnlyDatabase> CreateAsync()
    {
        var db = CoveContextFactory.CreateSqliteContextWithoutSchema();
        await SqliteJournalSchema.CreateAsync(db);
        return new JournalOnlyDatabase(db);
    }

    public IServiceCollection HostServices(ILogger? log = null)
    {
        var services = new ServiceCollection();
        services.AddExtensionScopes();
        services.AddScoped<DbContext>(_ => CoveContextFactory.NewContextBeside(_db));
        services.AddSingleton<IEventBus>(new CapturingEventBus());
        if (log is not null)
        {
            services.AddCapturedLog(log);
        }

        return services;
    }

    public ValueTask DisposeAsync() => _db.DisposeAsync();
}
