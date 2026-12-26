using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Setup;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapMissingMonitorAllEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/missing/monitor-all",
            ([AsParameters] EntityRoute route, [AsParameters] MissingListNarrowing narrowing,
             ICurrentPrincipalAccessor principal, [FromServices] IAuthorizationService authz,
             BackgroundWork work, WhisparrAccess whisparr, CancellationToken ct)
                => EnqueueMissingMonitorAllAsync(
                    route, new MissingMarkAll(narrowing, MissingBulkVerb.Monitor),
                    principal, authz, work, whisparr, ct))
            .WithName("WhisparrSyncMonitorAllMissing")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/missing/unmonitor-all",
            ([AsParameters] EntityRoute route, [AsParameters] MissingListNarrowing narrowing,
             ICurrentPrincipalAccessor principal, [FromServices] IAuthorizationService authz,
             BackgroundWork work, WhisparrAccess whisparr, CancellationToken ct)
                => EnqueueMissingMonitorAllAsync(
                    route, new MissingMarkAll(narrowing, MissingBulkVerb.Unmonitor),
                    principal, authz, work, whisparr, ct))
            .WithName("WhisparrSyncUnmonitorAllMissing")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // The run id is answered immediately, because a catalogue is many requests to a third party.
    private async Task<Results<Ok<MissingBulkEnqueued>, BadRequest, ForbiddenProblem>>
        EnqueueMissingMonitorAllAsync(
            EntityRoute route,
            MissingMarkAll marking,
            ICurrentPrincipalAccessor principal,
            IAuthorizationService authz,
            BackgroundWork work,
            WhisparrAccess whisparr,
            CancellationToken ct)
    {
        var (_, coveId) = route;
        var ((q, filters), verb) = marking;

        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadEntity(route, out var entityKind))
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
                await EnqueueMissingMonitorAllAsync(
                    work,
                    new MissingMonitorAllBatch(
                        entityKind, coveId, Blank(q), Blank(filters), verb),
                    ct).ConfigureAwait(false),
                MissingRefusalKind.None));
    }

    // Exclusive because one scene can be reached from two entities, a video carrying a studio and
    // its performers at once, so overlapping runs would offer the same scene twice.
    private async Task<string> EnqueueMissingMonitorAllAsync(
        BackgroundWork work, MissingMonitorAllBatch batch, CancellationToken ct)
    {
        var (jobs, scopes, names) = work;
        var entity = await OneEntityAsync(names, batch.Kind, batch.CoveId, ct).ConfigureAwait(false);

        return jobs.Enqueue(
            Identity.JobTypePrefix + MissingMonitorAllJob.JobId,
            $"[{Name}] {(batch.Verb == MissingBulkVerb.Monitor ? "Monitor" : "Unmonitor")} "
                + $"every listed scene, {entity}",
            (progress, ct) => RunMissingMonitorAllAsync(batch, scopes, progress, ct),
            exclusive: true);
    }
}
