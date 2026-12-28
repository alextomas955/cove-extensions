using Cove.Core.Auth;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

internal static class ActivityEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/activity", ReadActivityAsync)
            .WithName("WhisparrSyncGetActivity")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);
    }

    // Whisparr's queue status answers counts and no rows, so the answer stays small however long
    // the queue is.
    private static async Task<Ok<WhisparrActivityView>> ReadActivityAsync(
        OptionsStore options, WhisparrTargets targets, CancellationToken ct)
    {
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var lastImport = stored.Connection?.LastImportAtUtc;

        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return TypedResults.Ok(new WhisparrActivityView(null, lastImport, null));
        }

        return TypedResults.Ok(new WhisparrActivityView(
            (await instance.ReadQueueStatusAsync(ct).ConfigureAwait(false)).Value,
            lastImport,
            WhisparrWebPage.LinksOn(WhisparrWebPage.AddressFor(stored.WhisparrWebAddress, instance.Binding))));
    }
}
