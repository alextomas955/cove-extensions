using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Contracts;

namespace WhisparrSync.Connection;

/// <summary>The route that reads Whisparr's own health.</summary>
internal static class HealthEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/whisparr-health",
            (ICurrentPrincipalAccessor principal, WhisparrTargets targets, CancellationToken ct)
                => ReadHealthAsync(principal, targets, ct))
            .WithName("WhisparrSyncGetWhisparrHealth")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);
    }

    // Nothing is cached: the instance re-runs its checks on its own schedule, and the page states
    // what it reports at the moment of the read.
    private static async Task<Results<Ok<WhisparrHealthView>, ForbiddenProblem>> ReadHealthAsync(
        ICurrentPrincipalAccessor principal, WhisparrTargets targets, CancellationToken ct)
    {
        if (!RoutePermissions.MayRead(principal))
        {
            return new ForbiddenProblem();
        }

        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return TypedResults.Ok(new WhisparrHealthView(HealthReadOutcome.NoInstanceConnected, []));
        }

        var answered = await instance.ReadHealthAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(answered.Value is { } messages
            ? new WhisparrHealthView(HealthReadOutcome.Read, messages)
            : new WhisparrHealthView(HealthReadOutcome.DidNotReachWhisparr, []));
    }
}
