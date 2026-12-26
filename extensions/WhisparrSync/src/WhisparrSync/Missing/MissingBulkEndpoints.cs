using System.Diagnostics;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;

namespace WhisparrSync.Missing;

/// <summary>The routes that start a job over the scenes of the Missing tab.</summary>
internal sealed class MissingBulkEndpoints(
    IAuthorizationService authz, EntityJobs jobs, CredentialPort credentials)
{
    internal static void MapSelection(IEndpointRouteBuilder endpoints)
        => endpoints.MapPost("/entity/{kind}/{coveId}/missing/bulk-monitor",
            ([AsParameters] EntityRoute route, MissingBulkRequest request,
             ICurrentPrincipalAccessor principal, MissingBulkEndpoints routes, CancellationToken ct)
                => routes.StartSelectionAsync(route, request, principal, ct))
            .WithName("WhisparrSyncMonitorMissingSelection")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

    internal static void MapLists(IEndpointRouteBuilder endpoints)
    {
        MapList(endpoints, "monitor-all", "WhisparrSyncMonitorAllMissing", MissingBulkVerb.Monitor);
        MapList(endpoints, "unmonitor-all", "WhisparrSyncUnmonitorAllMissing", MissingBulkVerb.Unmonitor);
    }

    // The verb comes from the route the reader pressed, never from a value the request carries.
    private static void MapList(
        IEndpointRouteBuilder endpoints, string action, string name, MissingBulkVerb verb)
        => endpoints.MapPost("/entity/{kind}/{coveId}/missing/" + action,
            ([AsParameters] EntityRoute route, [AsParameters] MissingListNarrowing narrowing,
             ICurrentPrincipalAccessor principal, MissingBulkEndpoints routes, CancellationToken ct)
                => routes.StartListAsync(route, narrowing, verb, principal, ct))
            .WithName(name)
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

    // Bounded to one page of scenes: a longer body is one no page of this surface can produce, and the
    // run's cost grows with what it carries.
    //
    // One job for the whole selection: a job per scene would put a page of rows in the host's job list
    // for one gesture.
    private Task<Results<Ok<MissingBulkEnqueued>, BadRequest, ForbiddenProblem>> StartSelectionAsync(
        EntityRoute route,
        MissingBulkRequest request,
        ICurrentPrincipalAccessor principal,
        CancellationToken ct)
    {
        var readable = request is { ProviderSceneIds.Count: > 0 and <= RouteInput.MaxMissingPerPage }
            && request.ProviderSceneIds.All(RouteInput.IsBoundedSceneId);

        return StartAsync(route, principal, readable, EnqueueAsync, ct);

        Task<string> EnqueueAsync(MonitoredEntity entity)
        {
            var scenes = JobQueue.Selected(request.ProviderSceneIds.Count, "scene", "scenes");
            if (request.Verb is MissingBulkVerb.Search)
            {
                var searched = new MissingSearchBatch(entity.Kind, entity.CoveId, request.ProviderSceneIds);
                return jobs.EnqueueAsync<MissingSearchJob>(
                    entity,
                    MissingBulkJob.JobId,
                    "Search " + scenes,
                    (job, progress, runCt) => job.RunAsync(searched, progress, runCt),
                    ct);
            }

            return EnqueueMarkAsync(
                entity,
                MissingBulkJob.JobId,
                new MissingBulkBatch(entity.Kind, entity.CoveId, request.Verb, request.ProviderSceneIds),
                scenes,
                ct);
        }
    }

    private Task<Results<Ok<MissingBulkEnqueued>, BadRequest, ForbiddenProblem>> StartListAsync(
        EntityRoute route,
        MissingListNarrowing narrowing,
        MissingBulkVerb verb,
        ICurrentPrincipalAccessor principal,
        CancellationToken ct)
        => StartAsync(
            route,
            principal,
            readable: true,
            entity => EnqueueMarkAsync(
                entity,
                MissingBulkJob.ListJobId,
                new MissingBulkBatch(
                    entity.Kind,
                    entity.CoveId,
                    verb,
                    TitleSearch: RouteInput.Blank(narrowing.Q),
                    Filters: RouteInput.Blank(narrowing.Filters)),
                "every listed scene",
                ct),
            ct);

    private Task<string> EnqueueMarkAsync(
        MonitoredEntity entity, string jobId, MissingBulkBatch batch, string scenes, CancellationToken ct)
        => jobs.EnqueueAsync<MissingBulkJob>(
            entity,
            jobId,
            batch.Verb switch
            {
                MissingBulkVerb.Monitor => "Monitor ",
                MissingBulkVerb.Unmonitor => "Unmonitor ",
                MissingBulkVerb.Search or _ => throw new UnreachableException(),
            } + scenes,
            (job, progress, runCt) => job.RunAsync(batch, progress, runCt),
            ct);

    // Answers the run id immediately: each scene is a request to a third party, so waiting for the run
    // would hold the browser open for its whole length.
    private async Task<Results<Ok<MissingBulkEnqueued>, BadRequest, ForbiddenProblem>> StartAsync(
        EntityRoute route,
        ICurrentPrincipalAccessor principal,
        bool readable,
        Func<MonitoredEntity, Task<string>> enqueue,
        CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        if (!RouteInput.TryReadEntity(route, out var kind) || !readable)
        {
            return TypedResults.BadRequest();
        }

        if (!await EntityReach.CallerMayReadAsync(authz, principal, kind, route.CoveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        if (await credentials.BindingAsync(ct).ConfigureAwait(false) is null)
        {
            return TypedResults.Ok(
                new MissingBulkEnqueued(null, MissingRefusalKind.NoInstanceConnected));
        }

        return TypedResults.Ok(
            new MissingBulkEnqueued(
                await enqueue(new MonitoredEntity(kind, route.CoveId)).ConfigureAwait(false),
                MissingRefusalKind.None));
    }
}
