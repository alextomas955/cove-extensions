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

namespace WhisparrSync.Linking;

/// <summary>The route that links the files of one studio or performer.</summary>
internal static class EntityLinkEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/link-files",
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrTargets targets, EntityIdentityPort identities,
             EntityJobs jobs, CancellationToken ct)
                => LinkEntityFilesAsync(
                    route, principal, targets, identities, jobs, ct))
            .WithName("WhisparrSyncLinkFiles")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // The route takes no body: the entity comes from the route, the folders from the library, and
    // the identity from stored rows, so a caller supplies nothing the outbound request carries.
    // Enqueued rather than awaited, so a caller does not hold a request thread for the length of
    // an entity's folder set.
    private static async Task<Results<Ok<LinkFilesEnqueued>, Accepted<LinkFilesEnqueued>, BadRequest, ForbiddenProblem>>
        LinkEntityFilesAsync(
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

        var identity = await target.IdentityOfAsync(identities, entityKind, coveId, ct)
            .ConfigureAwait(false);
        if (identity.Value is null)
        {
            return TypedResults.Ok(Refusing(identity.Refusal.Kind));
        }

        return TypedResults.Accepted(
            (string?)null,
            new LinkFilesEnqueued(
                await LinkEntityFilesJob.EnqueueAsync(jobs, entityKind, coveId, markListed: false, ct)
                    .ConfigureAwait(false),
                MonitorRefusalKind.None));

        static LinkFilesEnqueued Refusing(MonitorRefusalKind refusal)
            => new(null, refusal);
    }
}
