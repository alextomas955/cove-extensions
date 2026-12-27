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
    // Identity and metadata come from extension.json, which the host applies through
    // IManifestAware.ApplyManifest before reading any of them. The host reads each value straight off
    // the property, so an override declared here overrides the manifest silently.

    // Keys that only older versions wrote. The first held one scan row per file, and the other two held
    // the undo journal before it had its own tables.
    private static readonly string[] ObsoleteStoreKeys = ["last-scan-result", "revertlog", "journal-schema"];

    private AutoRenamer? _autoRenamer;

    public override void ConfigureServices(IServiceCollection services, ExtensionContext context)
    {
        ArgumentNullException.ThrowIfNull(services);
        base.ConfigureServices(services, context);

        // The host hands an extension its store through SetStore and registers it in no container.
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

        // Optional. With no library paths an item carrying a folder template plans as SkipUnanchored
        // and says so, so the cost is visible.
        if (services.GetService<CoveConfiguration>() is null)
        {
            LogNoCoveConfiguration(log);
        }

        // Stays the first database touch: the host has already had its chance to apply this
        // extension's schema migration on every load path, so by here the journal exists or never
        // will.
        await AssertJournalIsReachableAsync(scopes, log, ct);

        // Deleted unconditionally and never read. Cove's bulk extension-data read serializes every value
        // an extension owns into one response, so one oversized value fails every settings read this
        // extension serves. The host exposes no per-key size probe, so a conditional purge would have to
        // load the string that cannot be loaded.
        try
        {
            foreach (var key in ObsoleteStoreKeys)
            {
                await Store.DeleteAsync(key, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A load that refuses to complete because the cleanup failed leaves the user worse off
            // than the oversized value does. Cancellation is not a purge failure and propagates.
            LogObsoleteValuePurgeFailed(log, ex);
        }

        // A stored blob keyed by tag or performer name does not bind to the current model, and the
        // options store answers a bind failure with defaults, so leaving it unconverted shows an
        // empty settings panel and renames nothing the user configured. Guarded like the cleanup
        // above: every path that could fix a failure is behind a panel this extension serves.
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

    // Refuses to load when the undo journal cannot be read. The host logs a failed migration, stops
    // applying, and loads the extension anyway, so a migration that never landed would leave every
    // rename moving files with no record of where they came from, looking exactly like a working
    // install. A throw here makes the host disable this extension alone.
    //
    // Creates no table: the host owns applying and receipting migrations, and a bootstrap here would
    // write no receipt.
    private static async Task AssertJournalIsReachableAsync(
        IExtensionServiceScopeFactory scopes, ILogger log, CancellationToken ct)
    {
        try
        {
            // An unelevated read returns zero rows with no error, which is the failure this check
            // exists to catch.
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

    // Written before the throw that refuses the load, because the host reports that throw as a
    // disable with no table named.
    [LoggerMessage(
        EventId = 1063, Level = LogLevel.Error,
        Message = "[Renamer] the undo journal table '{Table}' cannot be read; refusing to load rather than rename unjournalled")]
    private static partial void LogJournalUnreachable(ILogger log, Exception ex, string table);

    [LoggerMessage(
        EventId = 1066, Level = LogLevel.Warning,
        Message = "[Renamer] could not convert the stored options to stable entity ids; the settings page may stay unreadable until the next load retries")]
    private static partial void LogOptionsMigrationFailed(ILogger log, Exception ex);

    // The library anchor is unavailable for the whole load, so every destination measured from a file's
    // own library path plans as SkipUnanchored until the host supplies its configuration.
    [LoggerMessage(
        EventId = 1074, Level = LogLevel.Warning,
        Message = "[Renamer] the host supplied no Cove configuration; destinations measured from a file's own library path cannot be resolved")]
    private static partial void LogNoCoveConfiguration(ILogger log);
}
