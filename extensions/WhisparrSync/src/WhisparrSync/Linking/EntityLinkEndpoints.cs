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

namespace WhisparrSync.Linking;

internal static class EntityLinkEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/link-files", LinkEntityFilesAsync)
            .WithName("WhisparrSyncLinkFiles")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    private static async Task<Results<Ok<LinkFilesEnqueued>, Accepted<LinkFilesEnqueued>, BadRequest>>
        LinkEntityFilesAsync(
            [AsParameters] EntityRoute route,
            WhisparrTargets targets,
            EntityIdentityPort identities,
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
            return TypedResults.Ok(Refusing(RefusalKind.NotConfigured));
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
                RefusalKind.None));

        static LinkFilesEnqueued Refusing(RefusalKind refusal)
            => new(null, refusal);
    }
}
