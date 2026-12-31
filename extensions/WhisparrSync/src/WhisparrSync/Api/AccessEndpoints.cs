using Cove.Core.Auth;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Contracts;

namespace WhisparrSync.Api;

internal static class AccessEndpoints
{
    // Answered by the server, because Cove does not give an extension's UI its rule for matching a
    // wildcard permission.
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/access", ReadAccess)
            .WithName("WhisparrSyncGetAccess")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);
    }

    private static Ok<AccessView> ReadAccess(ICurrentPrincipalAccessor principal)
    {
        return TypedResults.Ok(new AccessView(
            Holds(RoutePermissions.UseKey),
            Holds(Permissions.ExtensionsConfigure),
            Holds(Permissions.SystemSettingsWrite),
            Holds(Permissions.VideosWrite)));

        bool Holds(string permission) => principal.Current?.Has(permission) == true;
    }
}
