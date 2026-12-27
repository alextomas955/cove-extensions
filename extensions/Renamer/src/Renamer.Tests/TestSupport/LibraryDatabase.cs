using System.Data.Common;
using Cove.Core.Auth;
using Cove.Core.Events;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Renamer.Tests.TestSupport;

// CoveContext adds its permission filters only on PostgreSQL. So a test here checks the principal of each
// command in CommandsExecuted, never the number of rows. Contexts are scoped, because the code under test
// opens its own scopes. The connection keeps the database alive.
internal sealed class LibraryDatabase : IAsyncDisposable
{
    private readonly SqliteConnection _conn;

    private LibraryDatabase(SqliteConnection conn) => _conn = conn;

    public FakePrincipalAccessor Principals { get; } = new();

    // One instance for every scope, so all questions are seen in one place. Cove registers it scoped.
    public RecordingAuthorizationService Authorization { get; } = new();

    // Principal is null when none was set.
    public readonly record struct ExecutedCommand(PrincipalKind? Principal, string Sql);

    public List<ExecutedCommand> CommandsExecuted { get; } = [];

    public static async Task<LibraryDatabase> CreateAsync()
    {
        var conn = CoveContextFactory.CreateConnection();
        await conn.OpenAsync();
        CoveContextFactory.CreateTables(conn);
        return new LibraryDatabase(conn);
    }

    public DbContext NewContext() => NewContext(null);

    private DbContext NewContext(IServiceProvider? scope) =>
        CoveContextFactory.NewContext(_conn, Principals, new ContextObserver(Principals, CommandsExecuted, scope));

    public ILogger? Log { get; set; }

    public IServiceCollection HostServices(params string[] libraryPaths)
    {
        var services = new ServiceCollection();
        services.AddExtensionScopes();
        services.AddSingleton<ICurrentPrincipalAccessor>(Principals);
        services.AddSingleton<IAuthorizationService>(Authorization);
        services.AddScoped(NewContext);
        services.AddSingleton<IEventBus>(new CapturingEventBus());
        services.AddLibraryPaths(libraryPaths);
        if (Log is not null)
        {
            services.AddCapturedLog(Log);
        }

        return services;
    }

    public ValueTask DisposeAsync() => _conn.DisposeAsync();

    private sealed class ContextObserver(
        ICurrentPrincipalAccessor principals, List<ExecutedCommand> sink, IServiceProvider? scope)
        : DbCommandInterceptor, ISaveChangesInterceptor
    {
        // Cove resolves services from the context's scope while it saves, so a save made while that
        // scope is being disposed fails there. SQLite alone would accept it.
        public ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            scope?.GetRequiredService<ICurrentPrincipalAccessor>();
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            sink.Add(new ExecutedCommand(principals.Current?.Kind, command.CommandText));
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        // ExecuteDelete and ExecuteUpdate use no reader, so without this they would leave no trace.
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            sink.Add(new ExecutedCommand(principals.Current?.Kind, command.CommandText));
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
