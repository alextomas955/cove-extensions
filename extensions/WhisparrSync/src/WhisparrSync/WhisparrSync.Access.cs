using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Contracts;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // The host gives an extension's UI no way to read the account's permissions, so the server
    // answers with the same check its own routes make.
    private void MapAccessEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(AccessRoute, (ICurrentPrincipalAccessor principal) => ReadAccess(principal))
            .WithName("WhisparrSyncGetAccess")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);
    }

    internal static Results<Ok<AccessView>, ForbiddenProblem> ReadAccess(ICurrentPrincipalAccessor principal)
        => HasReadPermission(principal)
            ? TypedResults.Ok(new AccessView(
                HasConfigurePermission(principal),
                principal.Current!.Has(Permissions.SystemSettingsWrite)))
            : new ForbiddenProblem();
}
