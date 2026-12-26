using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapHealthEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(HealthRoute,
            (ICurrentPrincipalAccessor principal, WhisparrTargets targets, CancellationToken ct)
                => ReadHealthAsync(principal, targets, ct))
            .WithName("WhisparrSyncGetWhisparrHealth")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);
    }

    // Nothing is cached: the instance re-runs its checks on its own schedule, and the page states
    // what it reports at the moment of the read.
    private static async Task<Results<Ok<WhisparrHealthView>, ForbiddenProblem>> ReadHealthAsync(
        ICurrentPrincipalAccessor principal, WhisparrTargets targets, CancellationToken ct)
    {
        if (!HasReadPermission(principal))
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
