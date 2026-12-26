using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapActivityEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(ActivityRoute,
            (ICurrentPrincipalAccessor principal, OptionsStore options, WhisparrTargets targets,
             CancellationToken ct)
                => ReadActivityAsync(principal, options, targets, ct))
            .WithName("WhisparrSyncGetActivity")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);
    }

    // The instance's queue status answers counts rather than rows, so the read stays one small
    // object however long the queue is.
    private static async Task<Results<Ok<WhisparrActivityView>, ForbiddenProblem>> ReadActivityAsync(
        ICurrentPrincipalAccessor principal, OptionsStore options, WhisparrTargets targets, CancellationToken ct)
    {
        if (!HasReadPermission(principal))
        {
            return new ForbiddenProblem();
        }

        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var lastImport = stored.Connection?.LastImportAtUtc;

        var count = await targets.ClientAsync(ct).ConfigureAwait(false) is { } instance
            ? (await instance.ReadQueueStatusAsync(ct).ConfigureAwait(false)).Value
            : null;

        return TypedResults.Ok(new WhisparrActivityView(count, lastImport));
    }
}
