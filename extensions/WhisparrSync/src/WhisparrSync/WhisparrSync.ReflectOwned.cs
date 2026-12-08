using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;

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
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);
    }

    // The route takes no body: the entity comes from the route, the folders from the library, and
    // the identity from stored rows, so a caller supplies nothing the outbound request carries.
    // The hard-link setting is read before anything leaves, and a skip is answered rather than
    // enqueued, because with that setting off every matched file would be copied in full.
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

        var decision = await ReflectOwnedDecisionAsync(target, ct).ConfigureAwait(false);
        if (!decision.Act)
        {
            return TypedResults.Ok(
                new ReflectOwnedEnqueued(decision.Reason, null, MonitorRefusalKind.None));
        }

        return TypedResults.Accepted(
            (string?)null,
            new ReflectOwnedEnqueued(
                null, EnqueueReflectOwned(work, entityKind, coveId), MonitorRefusalKind.None));

        static ReflectOwnedEnqueued Refusing(MonitorRefusalKind refusal)
            => new(null, null, refusal);
    }

    // Exclusive: two entities can hold files in one folder, since a video carries a studio and its
    // performers at once, so overlapping runs would issue overlapping attaches for one directory.
    private string EnqueueReflectOwned(
        BackgroundWork work, WhisparrEntityKind kind, int coveId)
    {
        var (jobs, scopes) = work;

        return jobs.Enqueue(
            OwnJobTypePrefix + ReflectOwnedJob.JobId,
            $"[{Name}] Reflect owned, one {kind}",
            (progress, ct) => RunReflectOwnedAsync(kind, coveId, scopes, progress, ct),
            exclusive: true);
    }
}
