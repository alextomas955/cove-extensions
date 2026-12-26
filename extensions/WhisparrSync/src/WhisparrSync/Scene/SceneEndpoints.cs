using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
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

        endpoints.MapPost("/scene/{coveId}/add",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             SceneActions actions, CancellationToken ct)
                => AddSceneAsync(
                    coveId, principal, targets, actions, ct))
            .WithName("WhisparrSyncAddScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/scene/{coveId}/monitor",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             SceneActions actions, CancellationToken ct)
                => MonitorSceneAsync(
                    coveId, principal, targets, actions, ct))
            .WithName("WhisparrSyncMonitorScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/scene/{coveId}/unmonitor",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             SceneActions actions, CancellationToken ct)
                => UnmonitorSceneAsync(
                    coveId, principal, targets, actions, ct))
            .WithName("WhisparrSyncUnmonitorScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/scene/{coveId}/exclude",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             SceneActions actions, CancellationToken ct)
                => ExcludeSceneAsync(
                    coveId, principal, targets, actions, ct))
            .WithName("WhisparrSyncExcludeScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/scene/{coveId}/remove-exclusion",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             SceneActions actions, CancellationToken ct)
                => RemoveSceneExclusionAsync(
                    coveId, principal, targets, actions, ct))
            .WithName("WhisparrSyncRemoveSceneExclusion")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/scene/{coveId}/search",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             SceneActions actions, CancellationToken ct)
                => SearchSceneNowAsync(
                    coveId, principal, targets, actions, ct))
            .WithName("WhisparrSyncSearchScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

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

    // Composes the scene add with the acquisition-suppressing flag set, so the instance is asked
    // to look for nothing.
    private static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        AddSceneAsync(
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
            await actions.AddAsync(
                coveId, connected, selection: null, ct)
                .ConfigureAwait(false));
    }

    // Sets the monitored flag and nothing else. The instance is asked to look for nothing now.
    private static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        MonitorSceneAsync(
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
            await actions.SetMonitoringAsync(
                monitored: true, coveId, connected, selection: null, ct)
                .ConfigureAwait(false));
    }

    // Governs what the instance takes from here on and retracts nothing already downloaded.
    private static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        UnmonitorSceneAsync(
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
            await actions.SetMonitoringAsync(
                monitored: false, coveId, connected, selection: null, ct)
                .ConfigureAwait(false));
    }

    // Whisparr downloads a monitored scene even while it is on the exclusion list, so the scene is
    // unmonitored as well. One a person already excluded and Whisparr does not monitor is in the state
    // asked for, so nothing is sent. The entry a date gate made does not keep the scene from being
    // added, so it is turned into the person's own. Retracts nothing already downloaded.
    private static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        ExcludeSceneAsync(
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
            await actions.ExcludeAsync(
                coveId, connected, selection: null, ct)
                .ConfigureAwait(false));
    }

    // The exclusion is addressed by the exclusion row's own identifier, so the list is read first.
    // A list naming no exclusion for the scene leaves it in the state asked for, so nothing is sent.
    private static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        RemoveSceneExclusionAsync(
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
            await actions.RemoveExclusionAsync(
                coveId, connected, ct)
                .ConfigureAwait(false));
    }

    // The one verb on this surface that can make an instance download.
    // The answer claims only that the instance holds the command, read back by the command's own
    // identifier. Nothing here waits for a download, reads a queue, or says a release was taken.
    private static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        SearchSceneNowAsync(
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
            await actions.SearchAsync(
                coveId, connected, selection: null, monitoredOnly: false, ct)
                .ConfigureAwait(false));
    }

    private static SceneDetailView NothingWasSent(SceneRefusalKind refusal)
        => new(refusal, WhisparrEntityState.StatusUnknown, null, null, null, false, null, false);
}
