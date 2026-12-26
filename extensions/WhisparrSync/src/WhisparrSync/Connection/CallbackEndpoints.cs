using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>The routes that register the import webhook and say how it stands.</summary>
internal static class CallbackEndpoints
{
    private const string NotAFullAddress = "not a full address with http:// or https:// at the start";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(CallbackAddress.Route + "/register",
            (RegisterCallbackRequest request, HttpContext http, ICurrentPrincipalAccessor principal,
             WhisparrTargets targets, CallbackRegistrar registrar, CallbackViewReader views,
             CancellationToken ct)
                => RegisterCallbackAsync(request, http, principal, targets, registrar, views, ct))
            .WithName("WhisparrSyncRegisterCallback")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresConnection()
            .DropsSetupReading();

        endpoints.MapGet(CallbackAddress.Route + "/status",
            (HttpContext http, ICurrentPrincipalAccessor principal, CallbackViewReader views,
             CancellationToken ct)
                => ReadCallbackStatusAsync(http, principal, views, ct))
            .WithName("WhisparrSyncGetCallbackStatus")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);
    }

    // The answer reports what a re-read of the instance's notification list found, not what the write
    // answered.
    private static async Task<Results<Ok<CallbackView>, ForbiddenProblem>> RegisterCallbackAsync(
        RegisterCallbackRequest request,
        HttpContext http,
        ICurrentPrincipalAccessor principal,
        WhisparrTargets targets,
        CallbackRegistrar registrar,
        CallbackViewReader views,
        CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        var before = await views.ReadAsync(http.Request, ct).ConfigureAwait(false);

        // The address comes from the row that holds the key, so a registration cannot write this
        // product's secret into the instance a save is moving away from. Refused here rather than by
        // handing an empty pair on, so an unconfigured connection reaches nothing that could make a
        // request.
        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return TypedResults.Ok(before with
            {
                Refusal = new RegistrationRefusal(RegistrationRefusalKind.NotSent, null, false),
            });
        }

        var candidates = registrar.CandidatesFor(
            request.CallbackAddress, before.CoveAddress, http.Request.Scheme, http.Connection.LocalPort);
        if (candidates.Count == 0)
        {
            return TypedResults.Ok(before with
            {
                Unreached = [new UnreachedAddress(request.CallbackAddress!.Trim(), NotAFullAddress)],
            });
        }

        var (outcome, reached) = await registrar.RegisterAsync(instance, candidates, ct).ConfigureAwait(false);
        return TypedResults.Ok(await views.ReadAsync(http.Request, ct).ConfigureAwait(false) with
        {
            Refusal = outcome.Refusal,
            Unreached = reached is null
                ? [.. candidates.Zip(outcome.Tests, (candidate, test) => new UnreachedAddress(candidate, test.Reason!))]
                : [],
        });
    }

    private static async Task<Results<Ok<CallbackView>, ForbiddenProblem>> ReadCallbackStatusAsync(
        HttpContext http, ICurrentPrincipalAccessor principal, CallbackViewReader views, CancellationToken ct)
        => RoutePermissions.MayConfigure(principal)
            ? TypedResults.Ok(await views.ReadAsync(http.Request, ct).ConfigureAwait(false))
            : new ForbiddenProblem();
}
