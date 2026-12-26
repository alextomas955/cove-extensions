using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Contracts;

namespace WhisparrSync.Api;

internal static class AccessEndpoints
{
    // The host gives an extension's UI no way to read the account's permissions, so the server
    // answers with the same check its own routes make.
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/access", (ICurrentPrincipalAccessor principal) => ReadAccess(principal))
            .WithName("WhisparrSyncGetAccess")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);
    }

    private static Results<Ok<AccessView>, ForbiddenProblem> ReadAccess(ICurrentPrincipalAccessor principal)
        => principal.Current is { } current && RoutePermissions.MayRead(principal)
            ? TypedResults.Ok(new AccessView(
                RoutePermissions.MayConfigure(principal),
                current.Has(Permissions.SystemSettingsWrite)))
            : new ForbiddenProblem();
}
