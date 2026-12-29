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
            .RequireCovePermission(Permissions.FilesRead)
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
            .RequireCovePermission(Permissions.FilesRead)
            .WithName("RenamerGetScanRows")
            .WithSummary("Read a page of a scan's planned renames")
            .WithDescription(
                "A POST because the cursor, the search and the settings the scan ran under travel in the body. A page carries the cursor the next one resumes from; a page without one ends the walk. A page may also stop on the server's per-request budget with the library only partly examined, which is not the same as having no more results.");
    }

    // The job runs after the request is gone, so it takes a copy of the caller. It checks every item itself: a
    // permission for a kind does not cover every item of it. The run id is made here because the job needs it before
    // Enqueue returns one.
    internal static Accepted<ScanEnqueued> ScanLibraryEnqueue(
        ScanLibraryRequest? body, ICurrentPrincipalAccessor principal, JobQueue jobs, LibraryScanJob scan,
        OptionsStore options)
    {
        var overrideOptions = body?.Options is { } unsaved ? options.Repair(unsaved) : null;

        var readableKinds = RoutePermissions.HeldKinds(principal, write: false);
        var caller = EntityAuthorization.Snapshot(principal.Current);
        var run = new ScanRun(Guid.NewGuid().ToString("N"), RoutePermissions.OwnerKeyOf(principal));

        var jobId = jobs.Enqueue(
            "scan-library",
            "Scan library",
            (progress, ct) => scan.RunAsync(caller, readableKinds, overrideOptions, run, progress, ct));

        return TypedResults.Accepted((string?)null, new ScanEnqueued(jobId, run.RunId));
    }

    // Filtered again by kind, because the caller may have lost a permission since the scan.
    internal static async Task<Results<Ok<ScanSummaryView>, NotFound>> ScanLibraryResultAsync(
        string runId, ICurrentPrincipalAccessor principal, RunSummaryStore summaries, CancellationToken ct)
    {
        var summary = await summaries.ReadScanAsync(runId, RoutePermissions.OwnerKeyOf(principal), ct);
        return summary is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(ScanSummaryView.From(summary, RoutePermissions.HeldKinds(principal, write: false)));
    }

    // Planned now with the settings in the request and not read from the scan. A caller that sends the settings it
    // scanned with gets matching rows.
    internal static async Task<Ok<ScanRowsPage>> ScanRowsAsync(
        ScanRowsRequest? body, ICurrentPrincipalAccessor principal, ScanRowPager pager, OptionsStore options,
        ILogger<RouteLookups> log, CancellationToken ct)
    {
        var cursor = body?.Kind is { } cursorKind
            ? new ScanCursor(cursorKind, Math.Max(body.AfterEntityId ?? 0, 0))
            : null;

        var scanOptions = body?.Options is { } unsaved ? options.Repair(unsaved) : await options.LoadAsync(ct);
        var lookups = RouteLookups.From(scanOptions, log);
        // The scan leaves out a kind that is off, so the rows must too.
        var kinds = RoutePermissions.HeldKinds(principal, write: false)
            .Where(scanOptions.IsKindEnabled)
            .ToArray();

        var page = await pager.PageAsync(
            kinds, cursor, body?.Take ?? 0, new ScanRowFilter(body?.Query, body?.Bucket), scanOptions, lookups, ct);

        return TypedResults.Ok(page);
    }
}
