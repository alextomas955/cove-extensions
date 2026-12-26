using System.Diagnostics;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;

namespace WhisparrSync.Missing;

/// <summary>The route that runs one action on a selection of missing scenes.</summary>
internal static class MissingBulkEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/missing/bulk-monitor",
            ([AsParameters] EntityRoute route, MissingBulkRequest request,
             ICurrentPrincipalAccessor principal, [FromServices] IAuthorizationService authz,
             EntityJobs jobs, CredentialPort credentials, CancellationToken ct)
                => EnqueueMissingBulkMonitorAsync(
                    route, request, principal, authz, jobs, credentials, ct))
            .WithName("WhisparrSyncMonitorMissingSelection")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // Answers the run id immediately. A selection is a page of scenes and each one is a request to a
    // third party, so waiting for the run would hold the browser open for its whole length.
    private static async Task<Results<Ok<MissingBulkEnqueued>, BadRequest, ForbiddenProblem>>
        EnqueueMissingBulkMonitorAsync(
            EntityRoute route,
            MissingBulkRequest request,
            ICurrentPrincipalAccessor principal,
            IAuthorizationService authz,
            EntityJobs jobs,
            CredentialPort credentials,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        // Bounded to one page of scenes: a longer body is one no page of this surface can produce,
        // and the run's cost grows with what it carries.
        if (!RouteInput.TryReadEntity(route, out var entityKind)
            || request is not { ProviderSceneIds.Count: > 0 }
            || request.ProviderSceneIds.Count > RouteInput.MaxMissingPerPage
            || !request.ProviderSceneIds.All(RouteInput.IsBoundedSceneId))
        {
            return TypedResults.BadRequest();
        }

        if (!await EntityReach.CallerMayReadAsync(authz, principal, entityKind, coveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        if (await credentials.BindingAsync(ct).ConfigureAwait(false) is null)
        {
            return TypedResults.Ok(
                new MissingBulkEnqueued(null, MissingRefusalKind.NoInstanceConnected));
        }

        // One job for the whole selection: a job per scene would put a page of rows in the host's job
        // list for one gesture.
        var batch = new MissingBulkBatch(entityKind, coveId, request.ProviderSceneIds, request.Verb);
        var scenes = JobQueue.Selected(batch.ProviderSceneIds.Count, "scene", "scenes");
        return TypedResults.Ok(
            new MissingBulkEnqueued(
                await jobs.EnqueueAsync<MissingSelectionJob>(
                    new MonitoredEntity(entityKind, coveId),
                    MissingBulkJob.JobId,
                    $"{VerbLabelOf(batch.Verb)} {scenes}",
                    (job, progress, runCt) => job.RunAsync(batch, progress, runCt),
                    ct).ConfigureAwait(false),
                MissingRefusalKind.None));
    }

    // Every verb but these two runs as an unmonitor, so it is labelled as one.
    private static string VerbLabelOf(MissingBulkVerb verb)
        => verb switch
        {
            MissingBulkVerb.Monitor => "Monitor",
            MissingBulkVerb.Search => "Search",
            MissingBulkVerb.Unmonitor => "Unmonitor",
            _ => throw new UnreachableException(),
        };
}
