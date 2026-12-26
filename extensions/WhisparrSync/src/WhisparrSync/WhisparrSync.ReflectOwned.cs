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
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private static void MapReflectOwnedEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/reflect-owned",
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrTargets targets, EntityIdentityPort identities,
             EntityJobs jobs, CancellationToken ct)
                => ReflectOwnedEntityAsync(
                    route, principal, targets, identities, jobs, ct))
            .WithName("WhisparrSyncReflectOwned")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // The route takes no body: the entity comes from the route, the folders from the library, and
    // the identity from stored rows, so a caller supplies nothing the outbound request carries.
    // Enqueued rather than awaited, so a caller does not hold a request thread for the length of
    // an entity's folder set.
    private static async Task<Results<Ok<ReflectOwnedEnqueued>, Accepted<ReflectOwnedEnqueued>, BadRequest, ForbiddenProblem>>
        ReflectOwnedEntityAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            EntityIdentityPort identities,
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
            return TypedResults.Ok(Refusing(MonitorRefusalKind.NotConfigured));
        }

        var identity = await identities.ResolveAsync(entityKind, coveId, target, ct)
            .ConfigureAwait(false);
        if (identity.Value is null)
        {
            return TypedResults.Ok(Refusing(identity.Refusal.Kind));
        }

        return TypedResults.Accepted(
            (string?)null,
            new ReflectOwnedEnqueued(
                await EnqueueReflectOwnedAsync(jobs, entityKind, coveId, markListed: false, ct)
                    .ConfigureAwait(false),
                MonitorRefusalKind.None));

        static ReflectOwnedEnqueued Refusing(MonitorRefusalKind refusal)
            => new(null, refusal);
    }

    // markListed also monitors the scenes the instance lists that the library does not hold, after
    // the files are linked.
    private static Task<string> EnqueueReflectOwnedAsync(
        EntityJobs jobs, WhisparrEntityKind kind, int coveId, bool markListed, CancellationToken ct)
        => jobs.EnqueueAsync<LinkEntityFilesJob>(
            new MonitoredEntity(kind, coveId),
            ReflectOwnedJob.JobId,
            "Link my files",
            (job, progress, runCt) => job.RunAsync(kind, coveId, markListed, progress, runCt),
            ct);
}
