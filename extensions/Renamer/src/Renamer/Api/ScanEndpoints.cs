using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Renamer.Contracts;
using Renamer.Jobs;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Api;

/// <summary>The dry run of the whole library: its start, its totals and its rows a page at a time.</summary>
internal static class ScanEndpoints
{
    private const string ScanLibraryRoute = "/scan-library";
    private const string LastScanRoute = "/last-scan/{runId}";
    private const string ScanRowsRoute = "/scan-rows";

    internal static void Map(IEndpointRouteBuilder routes)
    {
        routes.MapPost(ScanLibraryRoute,
            (ScanLibraryRequest? body, ICurrentPrincipalAccessor principal, JobQueue jobs, LibraryScanJob scan,
                OptionsStore options)
                => ScanLibraryEnqueue(body, principal, jobs, scan, options))
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyRead)
            .WithName("RenamerScanLibrary")
            .WithSummary("Scan the whole library for planned renames")
            .WithDescription(
                "Enqueues the scan and returns the job to poll, along with the run id its totals are later read under. Rows are not read by run: they are paged from the settings the scan ran with.");

        routes.MapGet(LastScanRoute,
            (string runId, ICurrentPrincipalAccessor principal, RunSummaryStore summaries, CancellationToken ct)
                => ScanLibraryResultAsync(runId, principal, summaries, ct))
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyRead)
            .WithName("RenamerGetScanResult")
            .WithSummary("Read a finished scan's totals")
            .WithDescription(
                "Only the most recent run's figures are kept, so a run replaced by a later scan answers 404.");

        routes.MapPost(ScanRowsRoute,
            (ScanRowsRequest? body, ICurrentPrincipalAccessor principal, ScanRowPager pager, OptionsStore options,
                ILogger<RouteLookups> log, CancellationToken ct)
                => ScanRowsAsync(body, principal, pager, options, log, ct))
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyRead)
            .WithName("RenamerGetScanRows")
            .WithSummary("Read a page of a scan's planned renames")
            .WithDescription(
                "A POST because the cursor, the search and the settings the scan ran under travel in the body. A page carries the cursor the next one resumes from; a page without one ends the walk. A page may also stop on the server's per-request budget with the library only partly examined, which is not the same as having no more results.");
    }

    // Enqueues the whole-library scan. The optional body carries the caller's current options for a
    // dry run on unsaved edits; with no body it scans the saved options. The candidate ids are
    // server-derived per kind inside the job, so there are no ids in the request to bound.
    //
    // Returns 403 before any enqueue, then captures the principal's held read kinds into the job
    // closure: the detached job cannot re-resolve the principal, and this is how it applies the same
    // per-kind skip a partial-permission caller sees from a preview. A copy of the principal itself
    // is captured beside them, because holding a kind's read permission does not grant read access to
    // every entity of that kind and the job authorizes each candidate it derives.
    //
    // The run id is minted here rather than taken from Enqueue, whose id is not available to the job
    // body before it returns, and it is what the caller reads the figures back by. The owner key is
    // captured with it: the aggregate covers only the entities this caller could read, so it is this
    // caller's to read back and nobody else's.
    internal static Results<Accepted<ScanEnqueued>, ForbiddenProblem> ScanLibraryEnqueue(
        ScanLibraryRequest? body, ICurrentPrincipalAccessor principal, JobQueue jobs, LibraryScanJob scan,
        OptionsStore options)
    {
        if (!RoutePermissions.HasAnyRead(principal))
        {
            return new ForbiddenProblem();
        }

        // Parsed here, because the detached job cannot read the request.
        var overrideOptions = options.ParseUnsaved(body?.Options);

        var readableKinds = RoutePermissions.HeldKinds(principal, write: false);
        var caller = EntityAuthorization.Snapshot(principal.Current);
        var run = new ScanRun(Guid.NewGuid().ToString("N"), RoutePermissions.OwnerKeyOf(principal));

        var jobId = jobs.Enqueue(
            "scan-library",
            "Scan library",
            (progress, ct) => scan.RunAsync(caller, readableKinds, overrideOptions, run, progress, ct));

        return TypedResults.Accepted((string?)null, new ScanEnqueued(jobId, run.RunId));
    }

    // Reads back one whole-library scan's counts, summed over the kinds the caller may read: a run of
    // the caller's own may still span kinds they have since lost.
    internal static async Task<Results<Ok<ScanSummaryView>, NotFound, ForbiddenProblem>> ScanLibraryResultAsync(
        string runId, ICurrentPrincipalAccessor principal, RunSummaryStore summaries, CancellationToken ct)
    {
        if (!RoutePermissions.HasAnyRead(principal))
        {
            return new ForbiddenProblem();
        }

        var summary = await summaries.ReadScanAsync(runId, RoutePermissions.OwnerKeyOf(principal), ct);
        return summary is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(ScanSummaryView.From(summary, RoutePermissions.HeldKinds(principal, write: false)));
    }

    // One page of the whole-library dry run's rows, planned on demand over only the kinds the caller
    // may read. A null body means the first page, unfiltered.
    //
    // A live preview, not a snapshot read: the page is planned with the options in the request,
    // falling back to the saved ones, so a caller sending the blob it sent to /scan-library sees rows
    // consistent with that scan without the scan storing them.
    internal static async Task<Results<Ok<ScanRowsPage>, BadRequestProblem, ForbiddenProblem>> ScanRowsAsync(
        ScanRowsRequest? body, ICurrentPrincipalAccessor principal, ScanRowPager pager, OptionsStore options,
        ILogger<RouteLookups> log, CancellationToken ct)
    {
        if (!RoutePermissions.HasAnyRead(principal))
        {
            return new ForbiddenProblem();
        }

        if (!ScanBucket.TryParse(body?.Bucket, out var bucket))
        {
            return new BadRequestProblem("UNSUPPORTED_BUCKET", "That is not one of the result buckets.");
        }

        ScanCursor? cursor = null;
        if (!string.IsNullOrWhiteSpace(body?.Kind))
        {
            if (!RouteInput.TryParseKind(body.Kind, out var cursorKind))
            {
                return RouteInput.UnsupportedEntityType();
            }

            cursor = new ScanCursor(cursorKind, Math.Max(body.AfterEntityId ?? 0, 0));
        }

        var scanOptions = options.ParseUnsaved(body?.Options) ?? await options.LoadAsync(ct);
        var lookups = RouteLookups.From(scanOptions, log);
        // A kind turned off is dropped before the walk, exactly as the scan drops it. Left in,
        // it would fill the table with library-many rows saying the kind is off while the counts beside
        // that table exclude it. A cursor minted while the kind was on resumes at the next kind.
        var kinds = RenamableKinds.All
            .Where(k => principal.Current!.Has(EntityAccessGuard.PermissionsFor(k).Read) && scanOptions.IsKindEnabled(k))
            .ToArray();

        var page = await pager.PageAsync(
            kinds, cursor, body?.Take ?? 0, new ScanRowFilter(body?.Query, bucket), scanOptions, lookups, ct);

        return TypedResults.Ok(page);
    }
}
