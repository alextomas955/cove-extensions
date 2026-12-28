using Cove.Core.Auth;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

internal static class SceneEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/scene/{coveId}", SceneDetailAsync)
            .WithName("WhisparrSyncGetSceneDetail")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);

        MapAction(endpoints, "add", "WhisparrSyncAddScene", SceneBatchVerb.Add);
        MapAction(endpoints, "monitor", "WhisparrSyncMonitorScene", SceneBatchVerb.Monitor);
        MapAction(endpoints, "unmonitor", "WhisparrSyncUnmonitorScene", SceneBatchVerb.Unmonitor);
        MapAction(endpoints, "exclude", "WhisparrSyncExcludeScene", SceneBatchVerb.Exclude);
        MapAction(
            endpoints, "remove-exclusion", "WhisparrSyncRemoveSceneExclusion", SceneBatchVerb.RemoveExclusion);
        MapAction(endpoints, "search", "WhisparrSyncSearchScene", SceneBatchVerb.Search);

        endpoints.MapPost("/scene/{coveId}/quality-profile", ChangeQualityProfileAsync)
            .WithName("WhisparrSyncSetSceneQualityProfile")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    private static void MapAction(
        IEndpointRouteBuilder endpoints, string action, string name, SceneBatchVerb verb)
        => endpoints.MapPost("/scene/{coveId}/" + action,
            (int coveId, WhisparrTargets targets, SceneActions actions, CancellationToken ct)
                => ActAsync(verb, coveId, targets, actions, ct))
            .WithName(name)
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

    // A scene's state tests the exclusion first, so an unread exclusion list would let an excluded
    // scene read as monitored. A list that did not arrive therefore refuses the whole read.
    private static async Task<Results<Ok<SceneDetailView>, BadRequest>>
        SceneDetailAsync(
            int coveId,
            WhisparrTargets targets,
            SceneReader scenes,
            EntityFiles files,
            ICurrentPrincipalAccessor principal,
            CancellationToken ct)
    {
        if (coveId < 1)
        {
            return TypedResults.BadRequest();
        }

        var connected = await targets.ResolveAsync(ct).ConfigureAwait(false);
        var (resolved, refusal) = await scenes.ResolveAsync(coveId, connected, ct).ConfigureAwait(false);
        if (resolved is not (var target, var remoteId))
        {
            return TypedResults.Ok(NothingWasSent(refusal) with { Source = connected?.Source });
        }

        if (await resolved.ReadRowAsync(ct).ConfigureAwait(false) is not { } row
            || (await resolved.FindExclusionAsync(ct).ConfigureAwait(false)).Value is not { } exclusion)
        {
            return TypedResults.Ok(NothingWasSent(RefusalKind.DidNotReachWhisparr));
        }

        // A profile read that answers nothing is not a failed tab: the scene's own facts stand.
        var profiles = target.Counted(await target.Instance.ReadQualityProfilesAsync(ct).ConfigureAwait(false));

        var coveFolder = await files.FolderOfAsync(coveId, ct).ConfigureAwait(false);
        var view = SceneDetailProjector.Project(
            row,
            profiles,
            excluded: exclusion.ExclusionId is not null,
            coveHoldsAFile: coveFolder is not null);
        if (row.InstanceId is not { } sceneId)
        {
            return TypedResults.Ok(view);
        }

        var downloads = (await target.Instance.ReadDownloadsAsync([sceneId], ct).ConfigureAwait(false)).Value;
        var download = downloads?.GetValueOrDefault(sceneId);

        return TypedResults.Ok(view with
        {
            Download = WhisparrText.For(principal.Current, download),
            // A scene in the queue has a newer download than the one that failed.
            LastDownloadFailure = downloads is not null && download is null && WhisparrText.MayRead(principal.Current)
                ? await target.Instance.ReadLastDownloadFailureAsync(sceneId, ct).ConfigureAwait(false)
                : null,
            WhisparrUrl = WhisparrWebPage.Scene(target.PageAddress, remoteId),
        });
    }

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

    private static SceneDetailView NothingWasSent(RefusalKind refusal)
        => new(refusal, WhisparrEntityState.StatusUnknown, null, null, null, false, null, false);
}
