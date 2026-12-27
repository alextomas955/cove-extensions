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
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Setup;

namespace WhisparrSync.Monitoring;

/// <summary>The route that adds every scene the library has of one studio or performer.</summary>
internal static class AddMyScenesEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/add-my-scenes",
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             AddMyScenesAimReader aims, EntityJobs jobs, CancellationToken ct)
                => EnqueueAsync(route, principal, targets, aims, jobs, ct))
            .WithName("WhisparrSyncAddMyScenes")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // Takes no body: the entity comes from the route and every outbound value is read from the
    // library's own rows or the instance's record of the entity. Enqueued rather than awaited, so no
    // caller holds a request thread for the length of an entity's catalogue.
    private static async Task<Results<Ok<AddMyScenesEnqueued>, Accepted<AddMyScenesEnqueued>, BadRequest, ForbiddenProblem>>
        EnqueueAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            AddMyScenesAimReader aims,
            EntityJobs jobs,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        if (!RouteInput.TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(new AddMyScenesEnqueued(null, MonitorRefusalKind.NotConfigured));
        }

        var entity = new MonitoredEntity(entityKind, coveId);
        var resolved = await aims.ForRequestAsync(entity, target, ct).ConfigureAwait(false);
        if (resolved.Value is null)
        {
            return TypedResults.Ok(new AddMyScenesEnqueued(
                null,
                resolved.Refusal.Kind,
                resolved.Refusal.GoneQualityProfile,
                resolved.Refusal.LibraryPath));
        }

        return TypedResults.Accepted(
            (string?)null,
            new AddMyScenesEnqueued(
                await jobs.EnqueueAsync<AddMyScenesJob>(
                    entity,
                    AddMyScenesJob.JobId,
                    "Add my scenes",
                    (job, progress, runCt) => job.RunAsync(entity, progress, runCt),
                    ct).ConfigureAwait(false),
                MonitorRefusalKind.None));
    }
}
