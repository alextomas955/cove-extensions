using Cove.Core.Auth;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

internal static class HealthEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/whisparr-health", ReadHealthAsync)
            .WithName("WhisparrSyncGetWhisparrHealth")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);
    }

    private static async Task<Ok<WhisparrHealthView>> ReadHealthAsync(
        WhisparrTargets targets, OptionsStore options, ICurrentPrincipalAccessor principal, CancellationToken ct)
    {
        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return TypedResults.Ok(new WhisparrHealthView(HealthReadOutcome.NoInstanceConnected, []));
        }

        // The pause turns automatic search off, so Whisparr warns about it for as long as it lasts.
        var paused = (await options.LoadAsync(ct).ConfigureAwait(false)).Connection?.DownloadsTurnedOff is not null;
        var answered = await instance.ReadHealthAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(answered.Value is { } messages
            ? new WhisparrHealthView(
                HealthReadOutcome.Read,
                [.. messages
                    .Where(message => !paused || !HealthProjector.SaysNoAutomaticSearch(message))
                    .Select(message => WhisparrText.For(principal.Current, message))])
            : new WhisparrHealthView(HealthReadOutcome.DidNotReachWhisparr, []));
    }
}
