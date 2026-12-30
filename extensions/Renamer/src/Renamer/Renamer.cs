using Cove.Extensions.Shared;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Renamer.Execution;
using Renamer.Jobs;
using Renamer.Options;
using Renamer.Planner;

using CoveConfiguration = Cove.Core.Interfaces.CoveConfiguration;
using IJobService = Cove.Core.Interfaces.IJobService;

namespace Renamer;

public sealed partial class Renamer : FullExtensionBase
{
    // Do not override Id, Name or the other identity properties: Cove fills them from extension.json, and an
    // override replaces the manifest value with no warning.

    // Keys that only older versions wrote.
    private static readonly string[] ObsoleteStoreKeys = ["last-scan-result", "revertlog", "journal-schema"];

    private AutoRenamer? _autoRenamer;
    private JobQueue? _jobs;

    public override void ConfigureServices(IServiceCollection services, ExtensionContext context)
    {
        ArgumentNullException.ThrowIfNull(services);
        base.ConfigureServices(services, context);

        // Cove hands an extension its store through SetStore and registers it in no container.
        services.AddSingleton(services => new OptionsStore(
            Store, services.GetRequiredService<ILogger<OptionsStore>>()));
        services.AddSingleton(_ => new RunSummaryStore(Store));
        services.AddScoped(services => new StoredOptionsConversion(
            Store,
            services.GetRequiredService<IRenamerDataPort>(),
            services.GetRequiredService<ILogger<StoredOptionsConversion>>()));
        services.AddSingleton(services => new JobQueue(services.GetRequiredService<IJobService>(), Id, Name));

        // A run outlives the request that starts it, so it opens its own scopes.
        services.AddSingleton<RenameRunner>();
        services.AddSingleton<LibraryRenameJob>();
        services.AddSingleton<LibraryScanJob>();
        services.AddSingleton<AutoRenamer>();

        services.AddScoped<IRenamerDataPort, CoveRenamerDataPort>();
        services.AddScoped<RenamerPlanner>();
        services.AddScoped<ScanRowPager>();
        services.AddScoped<CoveRevertJournal>();
        services.AddScoped<UndoReplayer>();
        services.AddScoped<UndoRun>();
    }

    public override async Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        var scopes = services.GetRequiredService<IExtensionServiceScopeFactory>();
        var log = services.GetRequiredService<ILogger<Renamer>>();
        _autoRenamer = services.GetRequiredService<AutoRenamer>();
        _jobs = services.GetRequiredService<JobQueue>();

        // Loads anyway: with no library paths, an item that needs one plans as SkipUnanchored.
        if (services.GetService<CoveConfiguration>() is null)
        {
            LogNoCoveConfiguration(log);
        }

        // Cove has applied this extension's migrations before this point on every load path.
        await AssertJournalIsReachableAsync(scopes, log, ct);

        // Best effort from here on. Every way to repair a failure is in the settings page this extension
        // serves, so a cleanup that fails must not stop the load.
        //
        // Deleted without reading: Cove returns all of an extension's values in one response, so one
        // oversized value breaks the settings page, and there is no way to ask for a value's size.
        try
        {
            foreach (var key in ObsoleteStoreKeys)
            {
                await Store.DeleteAsync(key, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogObsoleteValuePurgeFailed(log, ex);
        }

        try
        {
            await RunAsSystem.RunInSystemScopeAsync(scopes, services =>
                services.GetRequiredService<StoredOptionsConversion>().RunAsync(ct));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogOptionsMigrationFailed(log, ex);
        }

        await base.InitializeAsync(services, ct);
    }

    /// <remarks>
    /// Cove does not stop the work of an extension that it unloads. After an update the old version would still
    /// copy a file, and the new version does not know about it and could copy that file too.
    /// </remarks>
    public override Task ShutdownAsync(CancellationToken ct = default)
    {
        _jobs?.CancelAll();
        _autoRenamer?.Stop();
        return base.ShutdownAsync(ct);
    }

    // Refuses to load when the undo journal cannot be read. Cove logs a failed migration and loads the
    // extension anyway, and then every rename would move files with no way to undo it. A throw here
    // disables this extension alone. Never create the table here: Cove records the migrations it applies,
    // and this would leave no record.
    private static async Task AssertJournalIsReachableAsync(
        IExtensionServiceScopeFactory scopes, ILogger log, CancellationToken ct)
    {
        try
        {
            await RunAsSystem.RunInSystemScopeAsync(scopes, services =>
                services.GetRequiredService<DbContext>().Set<RevertBatchEntity>().AsNoTracking().AnyAsync(ct));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogJournalUnreachable(log, ex, RevertJournalSchema.BatchTable);
            throw new InvalidOperationException(
                $"The undo journal table '{RevertJournalSchema.BatchTable}' could not be read, so a rename would "
                    + "move files with no record of where they came from and no way to undo it. The "
                    + "extension refuses to load rather than rename unjournalled.",
                ex);
        }
    }

    [LoggerMessage(
        EventId = 1053, Level = LogLevel.Warning,
        Message = "[Renamer] could not delete a value that an older version stored; the settings page may stay unreadable")]
    private static partial void LogObsoleteValuePurgeFailed(ILogger log, Exception ex);

    // Written before the throw, because Cove reports the throw without the table name.
    [LoggerMessage(
        EventId = 1063, Level = LogLevel.Error,
        Message = "[Renamer] the undo journal table '{Table}' cannot be read; refusing to load rather than rename unjournalled")]
    private static partial void LogJournalUnreachable(ILogger log, Exception ex, string table);

    [LoggerMessage(
        EventId = 1066, Level = LogLevel.Warning,
        Message = "[Renamer] could not convert the stored options to stable entity ids; the settings page may stay unreadable until the next load retries")]
    private static partial void LogOptionsMigrationFailed(ILogger log, Exception ex);

    [LoggerMessage(
        EventId = 1074, Level = LogLevel.Warning,
        Message = "[Renamer] the host supplied no Cove configuration; destinations measured from a file's own library path cannot be resolved")]
    private static partial void LogNoCoveConfiguration(ILogger log);
}
