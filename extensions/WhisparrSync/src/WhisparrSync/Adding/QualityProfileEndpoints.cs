using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Contracts;

namespace WhisparrSync.Adding;

internal static class QualityProfileEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
        => endpoints.MapGet("/adding/quality-profiles",
            (ICurrentPrincipalAccessor principal, QualityProfileReader profiles, CancellationToken ct)
                => ReadAsync(principal, profiles, ct))
            .WithName("WhisparrSyncGetQualityProfiles")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

    private static async Task<Results<Ok<QualityProfilesView>, ForbiddenProblem>> ReadAsync(
        ICurrentPrincipalAccessor principal, QualityProfileReader profiles, CancellationToken ct)
        => RoutePermissions.MayConfigure(principal)
            ? TypedResults.Ok(await profiles.ReadAsync(ct).ConfigureAwait(false))
            : new ForbiddenProblem();
}
