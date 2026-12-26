using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Adding;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

/// <summary>The route that adds every scene the library has of one studio or performer.</summary>
internal static class AddAllMissingEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/add-all-missing",
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             HeldEntityReader entities, EntityJobs jobs, IExtensionServiceScopeFactory scopes, CancellationToken ct)
                => AddAllMissingEntityAsync(route, principal, targets, entities, jobs, scopes, ct))
            .WithName("WhisparrSyncAddAllMissing")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // Takes no body: the entity comes from the route and every outbound value is read from the
    // library's own rows or the instance's record of the entity. Enqueued rather than awaited, so no
    // caller holds a request thread for the length of an entity's catalogue.
    private static async Task<Results<Ok<AddAllMissingEnqueued>, Accepted<AddAllMissingEnqueued>, BadRequest, ForbiddenProblem>>
        AddAllMissingEntityAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            HeldEntityReader entities,
            EntityJobs jobs,
            IExtensionServiceScopeFactory scopes,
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
            return TypedResults.Ok(new AddAllMissingEnqueued(null, MonitorRefusalKind.NotConfigured));
        }

        var resolved = await AddAllMissingAiming.ResolveAsync(
            entityKind,
            coveId,
            target,
            entities,
            addCt => AddDefaultsResolver.ForEntityInRequestAsync(
                scopes, target, new MonitoredEntity(entityKind, coveId), addCt),
            ct).ConfigureAwait(false);
        if (resolved.Value is null)
        {
            return TypedResults.Ok(new AddAllMissingEnqueued(
                null,
                resolved.Refusal.Kind,
                resolved.Refusal.GoneQualityProfile,
                resolved.Refusal.LibraryPath));
        }

        return TypedResults.Accepted(
            (string?)null,
            new AddAllMissingEnqueued(
                await jobs.EnqueueAsync<AddMyScenesJob>(
                    new MonitoredEntity(entityKind, coveId),
                    AddAllMissingJob.JobId,
                    "Add my scenes",
                    (job, progress, runCt) => job.RunAsync(entityKind, coveId, progress, runCt),
                    ct).ConfigureAwait(false),
                MonitorRefusalKind.None));
    }
}
