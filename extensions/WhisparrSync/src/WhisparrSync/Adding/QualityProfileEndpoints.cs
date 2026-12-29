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

namespace WhisparrSync.Adding;

internal static class QualityProfileEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
        => endpoints.MapGet("/adding/quality-profiles", ReadAsync)
            .WithName("WhisparrSyncGetQualityProfiles")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.UseOrConfigure);

    // A Whisparr that the held setup reading calls unreachable is not asked.
    private static async Task<Ok<QualityProfilesView>> ReadAsync(
        WhisparrTargets targets, SetupReadingHold setup, CancellationToken ct)
    {
        var instance = await targets.ClientAsync(ct).ConfigureAwait(false);
        var profiles = instance is null || setup.UnreachableAt(instance.Binding.BaseAddress.ToString())
            ? null
            : (await instance.ReadQualityProfilesAsync(ct).ConfigureAwait(false)).Value;

        return TypedResults.Ok(new QualityProfilesView(
            instance?.Binding.Instance,
            profiles is null
                ? null
                : [.. profiles.Offered.Select(held => new QualityProfileOffer(held.Id, held.Name, held.CutoffName))],
            profiles?.First?.Id));
    }
}
