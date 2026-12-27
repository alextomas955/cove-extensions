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
    // The host serves an account's permissions and does not give an extension's UI its rule for matching
    // a wildcard among them. So the server answers with the check Cove makes for the routes.
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/access", ReadAccess)
            .WithName("WhisparrSyncGetAccess")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);
    }

    private static Ok<AccessView> ReadAccess(ICurrentPrincipalAccessor principal)
    {
        return TypedResults.Ok(new AccessView(
            Array.Exists(RoutePermissions.Configure, Holds), Holds(Permissions.SystemSettingsWrite)));

        bool Holds(string permission) => principal.Current?.Has(permission) == true;
    }
}
