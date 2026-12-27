using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Setup;

namespace WhisparrSync.Adding;

internal static class QualityProfileEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
        => endpoints.MapGet("/adding/quality-profiles",
            (ICurrentPrincipalAccessor principal, WhisparrTargets targets, SetupReadingHold setup,
             CancellationToken ct)
                => ReadAsync(principal, targets, setup, ct))
            .WithName("WhisparrSyncGetQualityProfiles")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure);

    // An instance the held setup reading calls unreachable is not asked.
    private static async Task<Results<Ok<QualityProfilesView>, ForbiddenProblem>> ReadAsync(
        ICurrentPrincipalAccessor principal, WhisparrTargets targets, SetupReadingHold setup, CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        var instance = await targets.ClientAsync(ct).ConfigureAwait(false);
        var profiles = instance is null || setup.UnreachableAt(instance.Binding.BaseAddress.ToString())
            ? null
            : (await instance.ReadQualityProfilesAsync(ct).ConfigureAwait(false)).Value;

        return TypedResults.Ok(new QualityProfilesView(
            instance?.Binding.Instance,
            profiles is null
                ? null
                : [.. profiles.Offered.Select(held => new QualityProfileChoice(held.Id, held.Name))],
            profiles?.First?.Id));
    }
}
