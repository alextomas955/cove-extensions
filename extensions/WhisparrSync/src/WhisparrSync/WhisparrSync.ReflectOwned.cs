using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapReflectOwnedEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(ReflectOwnedRoute,
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrAccess whisparr, IEntityIdentityPort identities,
             BackgroundWork work, CancellationToken ct)
                => ReflectOwnedEntityAsync(
                    route, principal, whisparr, identities, work, ct))
            .WithName("WhisparrSyncReflectOwned")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();
    }

    // The route takes no body: the entity comes from the route, the folders from the library, and
    // the identity from stored rows, so a caller supplies nothing the outbound request carries.
    // Enqueued rather than awaited, so a caller does not hold a request thread for the length of
    // an entity's folder set.
    internal async Task<Results<Ok<ReflectOwnedEnqueued>, Accepted<ReflectOwnedEnqueued>, BadRequest, ForbiddenProblem>>
        ReflectOwnedEntityAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            IEntityIdentityPort identities,
            BackgroundWork work,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadEntity(route, out var entityKind)
            || !MonitorsKind(entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { } target)
        {
            return TypedResults.Ok(Refusing(MonitorRefusalKind.NotConfigured));
        }

        var identity = await IdentityOfAsync(identities, entityKind, coveId, target, ct)
            .ConfigureAwait(false);
        if (identity.ForeignId is null)
        {
            return TypedResults.Ok(Refusing(identity.Refusal));
        }

        return TypedResults.Accepted(
            (string?)null,
            new ReflectOwnedEnqueued(
                await EnqueueReflectOwnedAsync(work, entityKind, coveId, markListed: false, ct)
                    .ConfigureAwait(false),
                MonitorRefusalKind.None));

        static ReflectOwnedEnqueued Refusing(MonitorRefusalKind refusal)
            => new(null, refusal);
    }

    // Exclusive: two entities can hold files in one folder, since a video carries a studio and its
    // performers at once, so overlapping runs would issue overlapping attaches for one directory.
    // markListed also monitors the scenes the instance lists that the library does not hold, after
    // the files are linked.
    private async Task<string> EnqueueReflectOwnedAsync(
        BackgroundWork work, WhisparrEntityKind kind, int coveId, bool markListed,
        CancellationToken ct)
    {
        var (jobs, scopes, names) = work;
        var entity = await OneEntityAsync(names, kind, coveId, ct).ConfigureAwait(false);

        return jobs.Enqueue(
            OwnJobTypePrefix + ReflectOwnedJob.JobId,
            $"[{Name}] Reflect owned, {entity}",
            (progress, ct) => RunReflectOwnedAsync(kind, coveId, markListed, scopes, progress, ct),
            exclusive: true);
    }
}
