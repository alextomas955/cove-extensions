using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapActivityEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(ActivityRoute,
            (ICurrentPrincipalAccessor principal, WhisparrAccess whisparr, CancellationToken ct)
                => ReadActivityAsync(principal, whisparr, ct))
            .WithName("WhisparrSyncGetActivity")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);
    }

    // The instance's queue status answers counts rather than rows, so the read stays one small
    // object however long the queue is.
    internal static async Task<Results<Ok<WhisparrActivityView>, ForbiddenProblem>> ReadActivityAsync(
        ICurrentPrincipalAccessor principal, WhisparrAccess whisparr, CancellationToken ct)
    {
        if (!HasReadPermission(principal))
        {
            return new ForbiddenProblem();
        }

        var stored = await whisparr.Options.LoadAsync(ct).ConfigureAwait(false);
        var lastImport = stored.Connection?.LastImportAtUtc;

        var binding = await OutboundPair.BindingAsync(whisparr.Credentials, ct).ConfigureAwait(false);
        if (binding is null)
        {
            return TypedResults.Ok(new WhisparrActivityView(null, lastImport));
        }

        WhisparrResponse answered;
        try
        {
            answered = await whisparr.Instances(binding).ReadQueueStatusAsync(ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.QueueStatusReadContained(
                whisparr.Log, WhisparrSyncLog.Classify(failure), binding.BaseAddress.Host);
            return TypedResults.Ok(new WhisparrActivityView(null, lastImport));
        }

        int? count = answered.Outcome() is MonitorRefusalKind.None
            && ObjectIn(answered.Body)?["totalCount"] is JsonValue value
            && value.TryGetValue<int>(out var read)
            && read >= 0
                ? read
                : null;

        return TypedResults.Ok(new WhisparrActivityView(count, lastImport));
    }
}
