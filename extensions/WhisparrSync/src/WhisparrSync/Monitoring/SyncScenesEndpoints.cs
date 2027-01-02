using Cove.Core.Auth;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Setup;

namespace WhisparrSync.Monitoring;

internal static class SyncScenesEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/sync-scenes", EnqueueAsync)
            .WithName("WhisparrSyncSyncScenes")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();
    }

    // Enqueued, because the work takes as long as the entity's scenes are many.
    private static async Task<Results<Ok<SyncScenesEnqueued>, Accepted<SyncScenesEnqueued>, BadRequest>>
        EnqueueAsync(
            [AsParameters] EntityRoute route,
            WhisparrTargets targets,
            HeldEntityReader entities,
            EntityJobs jobs,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!RouteInput.TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(new SyncScenesEnqueued(null, RefusalKind.NotConfigured));
        }

        // Not whether a scene can be added. The job links the files also where none can.
        var held = await entities.ReadAsync(entityKind, coveId, target, ct).ConfigureAwait(false);
        if (held.Value is null)
        {
            return TypedResults.Ok(new SyncScenesEnqueued(null, held.Refusal));
        }

        var entity = new MonitoredEntity(entityKind, coveId);

        return TypedResults.Accepted(
            (string?)null,
            new SyncScenesEnqueued(
                await jobs.EnqueueAsync<SyncScenesJob>(
                    entity,
                    SyncScenesJob.JobId,
                    "Sync my scenes:",
                    (job, progress, runCt) => job.RunAsync(entity, progress, runCt),
                    ct).ConfigureAwait(false),
                RefusalKind.None));
    }
}
