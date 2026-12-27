using Cove.Core.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Renamer.Tests.TestSupport;

// A database carrying the undo journal and nothing else: the extension can complete the load-time
// check that reads the journal, and every read of a library table throws. The journal is created
// from the shipped migrations rather than from the entity model, so this fixture is wrong in the
// same way production would be wrong, rather than in its own way.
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

    public ServiceProvider BuildProvider(ILogger<Renamer>? log = null)
    {
        var services = new ServiceCollection();
        services.AddExtensionScopes();
        services.AddScoped<DbContext>(_ => CoveContextFactory.NewContextBeside(_db));
        services.AddSingleton<IEventBus>(new CapturingEventBus());
        if (log is not null)
        {
            services.AddSingleton(log);
        }

        return services.BuildServiceProvider();
    }

    public ValueTask DisposeAsync() => _db.DisposeAsync();
}
