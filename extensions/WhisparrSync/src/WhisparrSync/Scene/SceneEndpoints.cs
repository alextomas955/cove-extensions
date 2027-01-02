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

namespace WhisparrSync.Scene;

internal static class SceneEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/scene/{coveId}", SceneDetailAsync)
            .WithName("WhisparrSyncGetSceneDetail")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);

        // The run over a selection gives Whisparr the files itself, after the adds. So here the verb
        // only adds the scene, and link-file gives its file.
        MapAction(endpoints, "add", "WhisparrSyncAddScene", SceneBatchVerb.Sync);
        MapAction(endpoints, "monitor", "WhisparrSyncMonitorScene", SceneBatchVerb.Monitor);
        MapAction(endpoints, "unmonitor", "WhisparrSyncUnmonitorScene", SceneBatchVerb.Unmonitor);
        MapAction(endpoints, "exclude", "WhisparrSyncExcludeScene", SceneBatchVerb.Exclude);
        MapAction(
            endpoints, "remove-exclusion", "WhisparrSyncRemoveSceneExclusion", SceneBatchVerb.RemoveExclusion);
        MapAction(endpoints, "search", "WhisparrSyncSearchScene", SceneBatchVerb.Search);

        endpoints.MapPost("/scene/{coveId}/remove-download", RemoveDownloadsAsync)
            .WithName("WhisparrSyncRemoveSceneDownload")
            .RequireCovePermission(PermissionMode.All, RoutePermissions.RemoveDownloads)
            .RequiresSetup();

        endpoints.MapPost("/scene/{coveId}/quality-profile", ChangeQualityProfileAsync)
            .WithName("WhisparrSyncSetSceneQualityProfile")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();
    }

    private static void MapAction(
        IEndpointRouteBuilder endpoints, string action, string name, SceneBatchVerb verb)
        => endpoints.MapPost("/scene/{coveId}/" + action,
            (int coveId, WhisparrTargets targets, SceneActions actions, CancellationToken ct)
                => ActAsync(verb, coveId, targets, actions, ct))
            .WithName(name)
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();

    private static async Task<Results<Ok<SceneDetailView>, BadRequest>>
        SceneDetailAsync(int coveId, SceneDetailReader details, CancellationToken ct)
        => coveId < 1
            ? TypedResults.BadRequest()
            : TypedResults.Ok(await details.ReadAsync(coveId, ct).ConfigureAwait(false));

    private static async Task<Results<Ok<SceneActionResult>, BadRequest>>
        ActAsync(
            SceneBatchVerb verb,
            int coveId,
            WhisparrTargets targets,
            SceneActions actions,
            CancellationToken ct)
    {
        if (coveId < 1)
        {
            return TypedResults.BadRequest();
        }

        var connected = await targets.ResolveAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(
            await actions.ActAsync(verb, coveId, connected, selection: null, ct).ConfigureAwait(false));
    }

    private static async Task<Results<Ok<DownloadRemovalResult>, BadRequest>> RemoveDownloadsAsync(
        int coveId,
        ICurrentPrincipalAccessor principal,
        WhisparrTargets targets,
        SceneActions actions,
        CancellationToken ct)
    {
        if (coveId < 1)
        {
            return TypedResults.BadRequest();
        }

        var connected = await targets.ResolveAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(
            await actions.RemoveDownloadsAsync(coveId, connected, principal.Current, ct).ConfigureAwait(false));
    }

    private static async Task<Results<Ok<QualityProfileChangeResult>, BadRequest>> ChangeQualityProfileAsync(
        int coveId,
        QualityProfileChangeRequest request,
        WhisparrTargets targets,
        SceneActions actions,
        CancellationToken ct)
    {
        if (coveId < 1 || request.QualityProfileId < 1)
        {
            return TypedResults.BadRequest();
        }

        var connected = await targets.ResolveAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(new QualityProfileChangeResult(await actions
            .ChangeQualityProfileAsync(coveId, request.QualityProfileId, connected, ct)
            .ConfigureAwait(false)));
    }
}
