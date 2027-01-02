using System.Diagnostics;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Setup;

namespace WhisparrSync.Missing;

internal sealed class MissingBulkEndpoints(IAuthorizationService authz, EntityJobs jobs)
{
    internal static void MapSelection(IEndpointRouteBuilder endpoints)
        => endpoints.MapPost("/entity/{kind}/{coveId}/missing/bulk-monitor",
            ([AsParameters] EntityRoute route, MissingBulkRequest request,
             ICurrentPrincipalAccessor principal, MissingBulkEndpoints routes, CancellationToken ct)
                => routes.StartSelectionAsync(route, request, principal, ct))
            .WithName("WhisparrSyncMonitorMissingSelection")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();

    internal static void MapLists(IEndpointRouteBuilder endpoints)
    {
        MapList(endpoints, "monitor-all", "WhisparrSyncMonitorAllMissing", MissingBulkVerb.Monitor);
        MapList(endpoints, "unmonitor-all", "WhisparrSyncUnmonitorAllMissing", MissingBulkVerb.Unmonitor);
    }

    // The verb comes from the route, never from a value the request carries.
    private static void MapList(
        IEndpointRouteBuilder endpoints, string action, string name, MissingBulkVerb verb)
        => endpoints.MapPost("/entity/{kind}/{coveId}/missing/" + action,
            ([AsParameters] EntityRoute route, [AsParameters] MissingListNarrowing narrowing,
             ICurrentPrincipalAccessor principal, MissingBulkEndpoints routes, CancellationToken ct)
                => routes.StartListAsync(route, narrowing, verb, principal, ct))
            .WithName(name)
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();

    // Bounded to one page of scenes. One job for the whole selection, because a job per scene would
    // fill Cove's job list.
    private Task<Results<Ok<JobEnqueued>, BadRequest, ForbiddenProblem>> StartSelectionAsync(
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
                var searched = new MissingSearchBatch(entity.Kind, entity.CoveId, request.ProviderSceneIds)
                {
                    Caller = principal.Current,
                };
                return jobs.EnqueueAsync<MissingSearchJob>(
                    entity,
                    MissingBulkJob.JobId,
                    $"Search: {scenes} of",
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

    private Task<Results<Ok<JobEnqueued>, BadRequest, ForbiddenProblem>> StartListAsync(
        EntityRoute route,
        MissingListNarrowing narrowing,
        MissingBulkVerb verb,
        ICurrentPrincipalAccessor principal,
        CancellationToken ct)
        => StartAsync(
            route,
            principal,
            // Whisparr would download the excluded scenes that a monitoring run took.
            readable: !InstanceCatalogueQuery.AsksForExcluded(MissingFilterForm.Read(narrowing.Filters)),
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
                MissingBulkVerb.Monitor => "Monitor",
                MissingBulkVerb.Unmonitor => "Unmonitor",
                MissingBulkVerb.Exclude => "Exclude",
                MissingBulkVerb.RemoveExclusion => "Remove exclusion",
                MissingBulkVerb.Search => throw new UnreachableException(),
                _ => throw new UnreachableException(),
            } + $": {scenes} of",
            (job, progress, runCt) => job.RunAsync(
                batch with { LeavesOutCopies = batch.Verb is MissingBulkVerb.Monitor }, progress, runCt),
            ct);

    private async Task<Results<Ok<JobEnqueued>, BadRequest, ForbiddenProblem>> StartAsync(
        EntityRoute route,
        ICurrentPrincipalAccessor principal,
        bool readable,
        Func<MonitoredEntity, Task<string>> enqueue,
        CancellationToken ct)
    {
        if (!RouteInput.TryReadEntity(route, out var kind) || !readable)
        {
            return TypedResults.BadRequest();
        }

        if (!await EntityReach.MayReadAsync(authz, principal.Current, kind, route.CoveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        return TypedResults.Ok(
            new JobEnqueued(await enqueue(new MonitoredEntity(kind, route.CoveId)).ConfigureAwait(false)));
    }
}
