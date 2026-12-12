using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Setup;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapMissingMonitorAllEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(MissingMonitorAllRoute,
            ([AsParameters] EntityRoute route, [AsParameters] MissingCountNarrowing narrowing,
             ICurrentPrincipalAccessor principal, [FromServices] IAuthorizationService authz,
             BackgroundWork work, WhisparrAccess whisparr, CancellationToken ct)
                => EnqueueMissingMonitorAllAsync(
                    route, narrowing, principal, authz, work, whisparr, ct))
            .WithName("WhisparrSyncMonitorAllMissing")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();
    }

    // Studios and performers only. A tag's catalogue is the whole library's scene set rather than
    // one entity's, so the run would carry no bound. The run id is answered immediately, because a
    // catalogue is many requests to a third party.
    internal async Task<Results<Ok<MissingBulkEnqueued>, BadRequest, ForbiddenProblem>>
        EnqueueMissingMonitorAllAsync(
            EntityRoute route,
            MissingCountNarrowing narrowing,
            ICurrentPrincipalAccessor principal,
            IAuthorizationService authz,
            BackgroundWork work,
            WhisparrAccess whisparr,
            CancellationToken ct)
    {
        var (_, coveId) = route;
        var (q, filters) = narrowing;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadEntity(route, out var entityKind)
            || entityKind == WhisparrEntityKind.Tag)
        {
            return TypedResults.BadRequest();
        }

        if (!await CallerMayReadAsync(authz, principal, entityKind, coveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        if (await OutboundPair.BindingAsync(whisparr.Credentials, ct).ConfigureAwait(false) is null)
        {
            return TypedResults.Ok(
                new MissingBulkEnqueued(null, MissingRefusalKind.NoInstanceConnected));
        }

        return TypedResults.Ok(
            new MissingBulkEnqueued(
                EnqueueMissingMonitorAll(
                    work, new MissingMonitorAllBatch(entityKind, coveId, Blank(q), Blank(filters))),
                MissingRefusalKind.None));
    }

    // Exclusive because one scene can be reached from two entities, a video carrying a studio and
    // its performers at once, so overlapping runs would offer the same scene twice.
    private string EnqueueMissingMonitorAll(BackgroundWork work, MissingMonitorAllBatch batch)
    {
        var (jobs, scopes) = work;

        return jobs.Enqueue(
            OwnJobTypePrefix + MissingMonitorAllJob.JobId,
            $"[{Name}] Monitor every listed scene, {OneEntity(batch.Kind)}",
            (progress, ct) => RunMissingMonitorAllAsync(batch, scopes, progress, ct),
            exclusive: true);
    }
}
