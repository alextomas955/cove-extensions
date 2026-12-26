using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Contracts;

namespace WhisparrSync.Adding;

internal static class AddChoiceEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints, string routeBase)
        => endpoints.MapGet(routeBase + "/adding/choices",
            (ICurrentPrincipalAccessor principal, AddChoiceReader choices, CancellationToken ct)
                => ReadAsync(principal, choices, ct))
            .WithName("WhisparrSyncGetAddChoices")
            .WithTags(WhisparrSync.WireTag)
            .RequireCovePermission(PermissionMode.Any, WhisparrSync.ConfigurePermissions);

    private static async Task<Results<Ok<AddChoicesView>, ForbiddenProblem>> ReadAsync(
        ICurrentPrincipalAccessor principal, AddChoiceReader choices, CancellationToken ct)
        => WhisparrSync.HasConfigurePermission(principal)
            ? TypedResults.Ok(await choices.ReadAsync(ct).ConfigureAwait(false))
            : new ForbiddenProblem();
}
