using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Renamer.Contracts;
using Renamer.Jobs;
using static Cove.Extensions.Shared.MinimalApiPermissions;

namespace Renamer.Api;

/// <summary>Starts a rename of a selection or of the whole library, and answers what the latter did.</summary>
internal static class RenameEndpoints
{
    private const string RenamerRoute = "/renamer";
    private const string RenamerLibraryRoute = "/renamer-library";
    private const string LastLibraryRenameRoute = "/last-library-rename/{runId}";

    internal static void Map(IEndpointRouteBuilder routes)
    {
        routes.MapPost(RenamerRoute,
            (RenamerRequest req, ICurrentPrincipalAccessor principal, JobQueue jobs,
                RenameRunner runner, IAuthorizationService authz, CancellationToken ct)
                => RenamerEnqueue(req, principal, jobs, runner, authz, ct))
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyWrite)
            .WithName("RenamerRenameSelected")
            .WithSummary("Rename a named selection")
            .WithDescription(
                "Enqueues the rename of the given entities and returns at once with the job to poll. Every id is authorized before anything is enqueued, and one the caller may not write refuses the whole request, so an accepted job renames all of them or none were accepted.");

        routes.MapPost(RenamerLibraryRoute,
            (ICurrentPrincipalAccessor principal, JobQueue jobs, LibraryRenameJob rename)
                => RenamerLibraryEnqueue(principal, jobs, rename))
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyWrite)
            .WithName("RenamerRenameLibrary")
            .WithSummary("Rename the whole library")
            .WithDescription(
                "Enqueues the rename of every entity the caller may write and returns the job to poll.");

        routes.MapGet(LastLibraryRenameRoute,
            (string runId, ICurrentPrincipalAccessor principal, RunSummaryStore summaries, CancellationToken ct)
                => LibraryRenameResultAsync(runId, principal, summaries, ct))
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.AnyRead)
            .WithName("RenamerGetLibraryRenameResult")
            .WithSummary("Read a finished library rename's counts")
            .WithDescription(
                "Only the most recent run's counts are kept, so a run replaced by a later rename answers 404.");
    }

    // Returns 403 before any enqueue.
    //
    // One id the caller cannot write refuses the whole request, and the 403 carries no body, so the
    // response names none of the ids that were denied. The per-entity decision runs in the request
    // scope, where the caller's principal is live, so it needs no snapshot.
    internal static async Task<Results<Accepted<JobEnqueued>, BadRequestProblem, ForbiddenProblem>> RenamerEnqueue(
        RenamerRequest req, ICurrentPrincipalAccessor principal, JobQueue jobs,
        RenameRunner runner, IAuthorizationService authz, CancellationToken ct)
    {
        // The kind is resolved first so the check gates on that kind's write permission.
        if (!RouteInput.TryParseKind(req.EntityType, out var kind))
        {
            return RouteInput.UnsupportedEntityType();
        }

        var (_, writePermission) = EntityAccessGuard.PermissionsFor(kind);
        if (Forbidden(principal, writePermission) is { } denied)
        {
            return denied;
        }

        if (RouteInput.RefusedEntityIds(req.EntityIds) is { } refused)
        {
            return refused;
        }

        var allowed = await EntityAccessGuard.AllowedOnlyAsync(
            authz, principal.Current, kind, writePermission, req.EntityIds, ct);
        if (allowed.Count != req.EntityIds.Length)
        {
            return new ForbiddenProblem();
        }

        var jobId = jobs.Enqueue(
            "renamer-batch",
            "Rename selected",
            (progress, ct) => runner.RunSelectionAsync(kind, req.EntityIds, progress, ct));

        return TypedResults.Accepted((string?)null, new JobEnqueued(jobId));
    }

    // Enqueues the whole-library rename. No body and no caller-supplied id array, on the same terms
    // as the scan. Returns 403 before any enqueue, then captures the principal's held write kinds
    // into the job closure, because the detached job cannot re-resolve the principal. A copy of the
    // principal is captured beside them, because holding a kind's write permission does not grant
    // write access to every entity of that kind and the job authorizes each candidate it derives.
    internal static Results<Accepted<LibraryRenameEnqueued>, ForbiddenProblem> RenamerLibraryEnqueue(
        ICurrentPrincipalAccessor principal, JobQueue jobs, LibraryRenameJob rename)
    {
        if (!RoutePermissions.HasAnyWrite(principal))
        {
            return new ForbiddenProblem();
        }

        var writableKinds = RoutePermissions.HeldKinds(principal, write: true);
        var caller = EntityAuthorization.Snapshot(principal.Current);
        var runId = Guid.NewGuid().ToString("N");
        var ownerKey = RoutePermissions.OwnerKeyOf(principal);

        var jobId = jobs.Enqueue(
            "renamer-library",
            "Rename library",
            (progress, ct) => rename.RunAsync(
                caller, writableKinds, progress, ct, runId: runId, ownerKey: ownerKey));

        return TypedResults.Accepted((string?)null, new LibraryRenameEnqueued(jobId, runId));
    }

    // Reads back one whole-library rename's counts, on the same terms as /last-scan.
    internal static async Task<Results<Ok<LibraryRenameSummaryView>, NotFound, ForbiddenProblem>> LibraryRenameResultAsync(
        string runId, ICurrentPrincipalAccessor principal, RunSummaryStore summaries, CancellationToken ct)
    {
        if (!RoutePermissions.HasAnyRead(principal))
        {
            return new ForbiddenProblem();
        }

        var summary = await summaries.ReadLibraryRenameAsync(runId, RoutePermissions.OwnerKeyOf(principal), ct);
        return summary is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(LibraryRenameSummaryView.From(summary, RoutePermissions.HeldKinds(principal, write: false)));
    }
}
