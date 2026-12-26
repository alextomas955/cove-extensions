using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Contracts;

namespace WhisparrSync.Adding;

internal static class QualityProfileEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints, string routeBase)
        => endpoints.MapGet(routeBase + "/adding/quality-profiles",
            (ICurrentPrincipalAccessor principal, QualityProfileReader profiles, CancellationToken ct)
                => ReadAsync(principal, profiles, ct))
            .WithName("WhisparrSyncGetQualityProfiles")
            .WithTags(WhisparrSync.WireTag)
            .RequireCovePermission(PermissionMode.Any, WhisparrSync.ConfigurePermissions);

    private static async Task<Results<Ok<QualityProfilesView>, ForbiddenProblem>> ReadAsync(
        ICurrentPrincipalAccessor principal, QualityProfileReader profiles, CancellationToken ct)
        => WhisparrSync.HasConfigurePermission(principal)
            ? TypedResults.Ok(await profiles.ReadAsync(ct).ConfigureAwait(false))
            : new ForbiddenProblem();
}
