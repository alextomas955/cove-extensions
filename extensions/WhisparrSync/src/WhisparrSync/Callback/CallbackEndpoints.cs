using Cove.Core.Auth;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Setup;

namespace WhisparrSync.Callback;

internal static class CallbackEndpoints
{
    private const string NotAFullAddress = "not a full address with http:// or https:// at the start";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(CallbackAddress.Route + "/register", RegisterCallbackAsync)
            .WithName("WhisparrSyncRegisterCallback")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresConnection()
            .DropsSetupReading();

        endpoints.MapGet(CallbackAddress.Route + "/status", ReadCallbackStatusAsync)
            .WithName("WhisparrSyncGetCallbackStatus")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);
    }

    // The answer reports what a read of Whisparr's connections found after the write.
    private static async Task<Ok<CallbackView>> RegisterCallbackAsync(
        RegisterCallbackRequest request,
        HttpContext http,
        WhisparrTargets targets,
        CallbackRegistrar registrar,
        CallbackViewReader views,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var before = await views.ReadAsync(http.Request, ct).ConfigureAwait(false);

        // The address comes from the row that holds the key, so a registration cannot write the
        // secret into a Whisparr that a save is moving away from.
        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return TypedResults.Ok(before with
            {
                Refusal = new RegistrationRefusal(RegistrationRefusalKind.NotSent, null, false),
            });
        }

        var candidates = registrar.CandidatesFor(
            request.CallbackAddress, before.CoveAddress, http.Request.Scheme, http.Connection.LocalPort);
        if (candidates.Count == 0 && request.CallbackAddress is { } entered)
        {
            return TypedResults.Ok(before with
            {
                Unreached = [new UnreachedAddress(entered.Trim(), NotAFullAddress)],
            });
        }

        var registration = await registrar.RegisterAsync(instance, candidates, ct).ConfigureAwait(false);
        return TypedResults.Ok(await views.ReadAsync(http.Request, ct).ConfigureAwait(false) with
        {
            Refusal = registration.Outcome.Refusal,
            Unreached = registration.Unreached,
        });
    }

    private static async Task<Ok<CallbackView>> ReadCallbackStatusAsync(
        HttpContext http, CallbackViewReader views, CancellationToken ct)
        => TypedResults.Ok(await views.ReadAsync(http.Request, ct).ConfigureAwait(false));
}
