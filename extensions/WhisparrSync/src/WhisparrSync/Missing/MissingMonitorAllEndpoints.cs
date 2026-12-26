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
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;

namespace WhisparrSync.Missing;

/// <summary>The routes that monitor or unmonitor every scene of the Missing tab.</summary>
internal static class MissingMonitorAllEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/missing/monitor-all",
            ([AsParameters] EntityRoute route, [AsParameters] MissingListNarrowing narrowing,
             ICurrentPrincipalAccessor principal, [FromServices] IAuthorizationService authz,
             EntityJobs jobs, CredentialPort credentials, CancellationToken ct)
                => EnqueueMissingMonitorAllAsync(
                    route, new MissingMarkAll(narrowing, MissingBulkVerb.Monitor),
                    principal, authz, jobs, credentials, ct))
            .WithName("WhisparrSyncMonitorAllMissing")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/missing/unmonitor-all",
            ([AsParameters] EntityRoute route, [AsParameters] MissingListNarrowing narrowing,
             ICurrentPrincipalAccessor principal, [FromServices] IAuthorizationService authz,
             EntityJobs jobs, CredentialPort credentials, CancellationToken ct)
                => EnqueueMissingMonitorAllAsync(
                    route, new MissingMarkAll(narrowing, MissingBulkVerb.Unmonitor),
                    principal, authz, jobs, credentials, ct))
            .WithName("WhisparrSyncUnmonitorAllMissing")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // The run id is answered immediately, because a catalogue is many requests to a third party.
    private static async Task<Results<Ok<MissingBulkEnqueued>, BadRequest, ForbiddenProblem>>
        EnqueueMissingMonitorAllAsync(
            EntityRoute route,
            MissingMarkAll marking,
            ICurrentPrincipalAccessor principal,
            IAuthorizationService authz,
            EntityJobs jobs,
            CredentialPort credentials,
            CancellationToken ct)
    {
        var (_, coveId) = route;
        var ((q, filters), verb) = marking;

        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        if (!RouteInput.TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (!await EntityReach.CallerMayReadAsync(authz, principal, entityKind, coveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        if (await credentials.BindingAsync(ct).ConfigureAwait(false) is null)
        {
            return TypedResults.Ok(
                new MissingBulkEnqueued(null, MissingRefusalKind.NoInstanceConnected));
        }

        var batch = new MissingMonitorAllBatch(entityKind, coveId, RouteInput.Blank(q), RouteInput.Blank(filters), verb);
        return TypedResults.Ok(
            new MissingBulkEnqueued(
                await jobs.EnqueueAsync<MissingListJob>(
                    new MonitoredEntity(entityKind, coveId),
                    MissingMonitorAllJob.JobId,
                    (verb == MissingBulkVerb.Monitor ? "Monitor" : "Unmonitor") + " every listed scene",
                    (job, progress, runCt) => job.RunAsync(batch, progress, runCt),
                    ct).ConfigureAwait(false),
                MissingRefusalKind.None));
    }
}
