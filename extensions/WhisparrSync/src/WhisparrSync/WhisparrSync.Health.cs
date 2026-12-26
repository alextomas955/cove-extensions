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
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private static void MapHealthEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/whisparr-health",
            (ICurrentPrincipalAccessor principal, WhisparrAccess whisparr, CancellationToken ct)
                => ReadHealthAsync(principal, whisparr, ct))
            .WithName("WhisparrSyncGetWhisparrHealth")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);
    }

    // Nothing is cached: the instance re-runs its checks on its own schedule, and the page states
    // what it reports at the moment of the read.
    private static async Task<Results<Ok<WhisparrHealthView>, ForbiddenProblem>> ReadHealthAsync(
        ICurrentPrincipalAccessor principal, WhisparrAccess whisparr, CancellationToken ct)
    {
        if (!RoutePermissions.MayRead(principal))
        {
            return new ForbiddenProblem();
        }

        var binding = await OutboundPair.BindingAsync(whisparr.Credentials, ct).ConfigureAwait(false);
        if (binding is null)
        {
            return TypedResults.Ok(new WhisparrHealthView(HealthReadOutcome.NoInstanceConnected, []));
        }

        WhisparrResponse answered;
        try
        {
            answered = await whisparr.Instances(binding).ReadHealthAsync(ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.HealthReadContained(
                whisparr.Log, WhisparrSyncLog.Classify(failure), binding.BaseAddress.Host);
            return TypedResults.Ok(new WhisparrHealthView(HealthReadOutcome.DidNotReachWhisparr, []));
        }

        return TypedResults.Ok(
            answered.Outcome() is MonitorRefusalKind.None
            && HealthProjector.Messages(answered.Body) is { } messages
                ? new WhisparrHealthView(HealthReadOutcome.Read, messages)
                : new WhisparrHealthView(HealthReadOutcome.DidNotReachWhisparr, []));
    }
}
