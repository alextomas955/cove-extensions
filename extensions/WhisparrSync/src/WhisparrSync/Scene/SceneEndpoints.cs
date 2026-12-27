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
using WhisparrSync.Library;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

/// <summary>The routes of one scene of the library.</summary>
internal static class SceneEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/scene/{coveId}",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             SceneReader scenes, LibraryCardIdentityPort sceneCards, CancellationToken ct)
                => SceneDetailAsync(
                    coveId, principal, targets, scenes, sceneCards, ct))
            .WithName("WhisparrSyncGetSceneDetail")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);

        MapAction(endpoints, "add", "WhisparrSyncAddScene", SceneBatchVerb.Add);
        MapAction(endpoints, "monitor", "WhisparrSyncMonitorScene", SceneBatchVerb.Monitor);
        MapAction(endpoints, "unmonitor", "WhisparrSyncUnmonitorScene", SceneBatchVerb.Unmonitor);
        MapAction(endpoints, "exclude", "WhisparrSyncExcludeScene", SceneBatchVerb.Exclude);
        MapAction(
            endpoints, "remove-exclusion", "WhisparrSyncRemoveSceneExclusion", SceneBatchVerb.RemoveExclusion);
        MapAction(endpoints, "search", "WhisparrSyncSearchScene", SceneBatchVerb.Search);
    }

    private static void MapAction(
        IEndpointRouteBuilder endpoints, string action, string name, SceneBatchVerb verb)
        => endpoints.MapPost("/scene/{coveId}/" + action,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             SceneActions actions, CancellationToken ct)
                => ActAsync(verb, coveId, principal, targets, actions, ct))
            .WithName(name)
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

    // Nothing is cached, so what the tab states is what the instance held at that moment.
    // The exclusion list is read as well as the scene, because the state vocabulary tests exclusion
    // first: an unread list would let an excluded scene read as monitored, so a list that answered
    // nothing refuses the whole read.
    private static async Task<Results<Ok<SceneDetailView>, BadRequest, ForbiddenProblem>>
        SceneDetailAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            SceneReader scenes,
            LibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        if (!RoutePermissions.MayRead(principal))
        {
            return new ForbiddenProblem();
        }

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
            return TypedResults.Ok(NothingWasSent(SceneRefusalKind.DidNotReachWhisparr));
        }

        // A profile read that answers nothing is not a failed tab: the scene's own facts stand.
        var profiles = target.Counted(await target.Instance.ReadQualityProfilesAsync(ct).ConfigureAwait(false));

        var coveFolder = await sceneCards.FolderOfAsync(coveId, ct).ConfigureAwait(false);
        var view = SceneDetailProjector.Project(
            row,
            profiles,
            excluded: exclusion.ExclusionId is not null,
            coveHoldsAFile: coveFolder is not null);
        if (row.InstanceId is not { } sceneId)
        {
            return TypedResults.Ok(view);
        }

        var downloads = await target.Instance.ReadDownloadsAsync([sceneId], ct).ConfigureAwait(false);

        return TypedResults.Ok(view with
        {
            Download = downloads.Value?.GetValueOrDefault(sceneId),
            WhisparrUrl = WhisparrWebPage.Scene(target.PageAddress, remoteId),
        });
    }

    private static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        ActAsync(
            SceneBatchVerb verb,
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            SceneActions actions,
            CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        if (coveId < 1)
        {
            return TypedResults.BadRequest();
        }

        var connected = await targets.ResolveAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(
            await actions.ActAsync(verb, coveId, connected, selection: null, ct).ConfigureAwait(false));
    }

    private static SceneDetailView NothingWasSent(SceneRefusalKind refusal)
        => new(refusal, WhisparrEntityState.StatusUnknown, null, null, null, false, null, false);
}
