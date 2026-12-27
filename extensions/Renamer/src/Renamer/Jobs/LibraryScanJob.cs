using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Jobs;

/// <summary>Which whole-library scan a stored aggregate is, and whose it is.</summary>
/// <remarks>
/// Minted by the enqueue and carried into the detached job, which can neither read the request nor
/// re-resolve the principal. <c>OwnerKey</c> is the host's <c>JobOwner</c> spelling, and null for a
/// principal the host gives no owner.
/// </remarks>
internal sealed record ScanRun(string RunId, string? OwnerKey);

/// <summary>
/// The whole-library dry run: plans every entity and stores a bounded aggregate. It returns no rows,
/// because nothing here may grow with the library.
/// </summary>
internal sealed partial class LibraryScanJob(
    IExtensionServiceScopeFactory scopes, OptionsStore options, RunSummaryStore summaries, ILogger<LibraryScanJob> log)
{
    // readableKinds is captured at enqueue time: the job runs detached from the request, so this is
    // the only way per-kind authorization reaches the body. A caller holding partial permission gets
    // a scan that omits the kinds they cannot read, not a 403 over the whole job. overrideOptions,
    // caller and run are captured for the same reason; the detached job cannot re-read the request
    // body and cannot re-resolve the principal.
    internal async Task RunAsync(
        CovePrincipal? caller, IReadOnlyList<RenamerFileKind> readableKinds, RenamerOptions? overrideOptions,
        ScanRun run, IJobProgress progress, CancellationToken ct)
    {
        var scanOptions = overrideOptions ?? await options.LoadAsync(ct);

        // Held for the whole run, and deliberately not elevated: the decision reads the caller from
        // its argument, not from the ambient principal. The calls are sequential from the page loop,
        // so one instance serves the run.
        await using var authzScope = scopes.CreateAsyncScope();
        var authz = authzScope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        AllowedIds allowedIds = (kind, ids, token) => EntityAccessGuard.AllowedOnlyAsync(
            authz, caller, kind, EntityAccessGuard.PermissionsFor(kind).Read, ids, token);

        // The whole body is elevated because RunCoreAsync takes a port, not a service provider,
        // so there is no narrower seam to wrap here.
        await RunAsSystem.RunInSystemScopeAsync(scopes, services => RunCoreAsync(
            services.GetRequiredService<IRenamerDataPort>(),
            readableKinds, scanOptions, allowedIds, run, progress, ct));
    }

    // Plans every entity of each readable kind through the planner /preview uses and persists one
    // bounded aggregate, mutating neither disk nor database. It stores per-kind counts, never the rows:
    // one oversized stored value makes Cove's bulk extension-data read fail for every key this
    // extension owns. /scan-rows serves the rows a page at a time.
    internal async Task RunCoreAsync(
        IRenamerDataPort port, IReadOnlyList<RenamerFileKind> readableKinds, RenamerOptions scanOptions,
        AllowedIds allowedIds, ScanRun run, IJobProgress progress, CancellationToken ct)
    {
        // A kind turned off in the options is dropped before it is walked. Planning it would fill the
        // scan with library-many rows whose only content is that the kind is off.
        var kinds = readableKinds.Where(scanOptions.IsKindEnabled).ToList();

        var lookups = RouteLookups.From(scanOptions, log);
        var planner = new RenamerPlanner(port);
        var aggregator = new ScanAggregator();

        // A count per kind, taken before the walk, so each planned entity can advance the bar. The
        // count drifts from what the pages yield while the scan runs, which is why the fraction below
        // is capped short of 1.0.
        var countByKind = new List<(RenamerFileKind Kind, int Count)>(kinds.Count);
        foreach (var kind in kinds)
        {
            ct.ThrowIfCancellationRequested();
            countByKind.Add((kind, await port.CountEntitiesAsync(kind, ct)));
        }

        int total = countByKind.Sum(k => k.Count);
        LogScanStarted(total, countByKind.Count);

        // An empty library or no readable kinds: guard the divisor and report 1.0 so the panel
        // completes.
        if (total == 0)
        {
            await summaries.SaveAsync(aggregator.ToSummary(run.RunId, run.OwnerKey), ct);
            LogScanDone(0, 0);
            progress.Report(1d, "Scan complete. Nothing to scan.");
            return;
        }

        int done = 0;
        foreach (var (kind, _) in countByKind)
        {
            // A page of ids at a time, keyed on the entity id, so no collection here grows with the
            // library. Each page is batch-loaded, and its entity graphs are released with the page. The
            // batch load returns database order, so each page is re-ordered by the ascending id list to
            // hold the progress cadence.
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

                    // A missing entry means the id vanished between the id-list query and the batch
                    // load. It contributes nothing.
                    if (byId.TryGetValue(id, out var entity))
                    {
                        aggregator.Fold(await planner.PlanLoadedEntity(entity, scanOptions, lookups, ct));
                    }

                    done++;
                    LogScanItemPlanned(done, total, kind, id);

                    // 1.0 is reserved for after the result is persisted, so the panel reads "complete"
                    // only once the result can be fetched.
                    progress.Report(Math.Min((double)done / total, 0.99), $"Scanning library… {done}/{total}");
                }
            }
        }

        await summaries.SaveAsync(aggregator.ToSummary(run.RunId, run.OwnerKey), ct);

        LogScanDone(aggregator.TotalFiles, total);
        progress.Report(1d, "Scan complete.");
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
