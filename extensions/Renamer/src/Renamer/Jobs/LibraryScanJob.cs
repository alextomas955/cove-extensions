using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Jobs;

/// <remarks><c>OwnerKey</c> is null for a caller that Cove gives no owner.</remarks>
internal sealed record ScanRun(string RunId, string? OwnerKey);

/// <summary>Plans the whole library and stores only totals, because rows would grow with it.</summary>
internal sealed partial class LibraryScanJob(
    IExtensionServiceScopeFactory scopes, OptionsStore options, RunSummaryStore summaries, ILogger<LibraryScanJob> log)
{
    // Everything about the caller is an argument, because the job runs after the request is gone. Kinds the
    // caller may not read are left out of the scan.
    internal async Task RunAsync(
        CovePrincipal? caller, IReadOnlyList<RenamerFileKind> readableKinds, RenamerOptions? overrideOptions,
        ScanRun run, IJobProgress progress, CancellationToken ct)
    {
        var scanOptions = overrideOptions ?? await options.LoadAsync(ct);

        // Not elevated: the access check uses the caller passed to it. One instance serves the run, because
        // the page loop calls it one page at a time.
        await using var authzScope = scopes.CreateAsyncScope();
        var authz = authzScope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        AllowedIds allowedIds = (kind, ids, token) => EntityAccessGuard.AllowedOnlyAsync(
            authz, caller, kind, EntityAccessGuard.PermissionsFor(kind).Read, ids, token);

        await RunAsSystem.RunInSystemScopeAsync(scopes, services => RunCoreAsync(
            services.GetRequiredService<IRenamerDataPort>(),
            readableKinds, scanOptions, allowedIds, run, progress, ct));
    }

    internal async Task RunCoreAsync(
        IRenamerDataPort port, IReadOnlyList<RenamerFileKind> readableKinds, RenamerOptions scanOptions,
        AllowedIds allowedIds, ScanRun run, IJobProgress progress, CancellationToken ct)
    {
        var kinds = readableKinds.Where(scanOptions.IsKindEnabled).ToList();

        var lookups = RouteLookups.From(scanOptions, log);
        var planner = new RenamerPlanner(port);
        var aggregator = new ScanAggregator();

        var countByKind = new List<(RenamerFileKind Kind, int Count)>(kinds.Count);
        foreach (var kind in kinds)
        {
            ct.ThrowIfCancellationRequested();
            countByKind.Add((kind, await port.CountEntitiesAsync(kind, ct)));
        }

        int total = countByKind.Sum(k => k.Count);
        LogScanStarted(total, countByKind.Count);

        if (total == 0)
        {
            await summaries.SaveAsync(aggregator.ToSummary(run.RunId, run.OwnerKey), ct);
            LogScanDone(0, 0);
            progress.Report(1d, "Nothing to rename.");
            return;
        }

        int done = 0;
        foreach (var (kind, _) in countByKind)
        {
            // Pages keep the memory use independent of the library. LoadEntitiesAsync returns no defined
            // order, so the ids give the order.
            var pages = EntityAccessGuard.AllowedPagesAsync(
                kind,
                (after, token) => port.LoadEntityIdPageAsync(kind, after, IRenamerDataPort.LoadChunkSize, token),
                allowedIds,
                ct);
            await foreach (var readable in pages)
            {
                var loaded = await port.LoadEntitiesAsync(kind, readable, ct);
                var byId = loaded.ToDictionary(e => e.EntityId);

                foreach (var id in readable)
                {
                    ct.ThrowIfCancellationRequested();

                    // The item can have been deleted since its id was read.
                    if (byId.TryGetValue(id, out var entity))
                    {
                        aggregator.Fold(await planner.PlanLoadedEntity(entity, scanOptions, lookups, ct));
                    }

                    done++;
                    LogScanItemPlanned(done, total, kind, id);

                    // The last step waits until the totals are stored, because the page then reads them.
                    progress.Report(
                        Math.Min((double)done / total, 0.99),
                        $"Checked {done} of {total} item{(total == 1 ? "" : "s")}");
                }
            }
        }

        await summaries.SaveAsync(aggregator.ToSummary(run.RunId, run.OwnerKey), ct);

        LogScanDone(aggregator.TotalFiles, total);
        progress.Report(1d, "Finished.");
    }

    [LoggerMessage(
        EventId = 1050, Level = LogLevel.Information,
        Message = "[Renamer] scan library: {Total} item(s) across {Kinds} kind(s) to plan")]
    private partial void LogScanStarted(int total, int kinds);

    [LoggerMessage(
        EventId = 1051, Level = LogLevel.Debug,
        Message = "[Renamer] scan library: planned {Done}/{Total} ({Kind} id={EntityId})")]
    private partial void LogScanItemPlanned(int done, int total, RenamerFileKind kind, int entityId);

    [LoggerMessage(
        EventId = 1052, Level = LogLevel.Information,
        Message = "[Renamer] scan library: complete: {Files} file(s) planned from {Total} item(s)")]
    private partial void LogScanDone(int files, int total);
}
