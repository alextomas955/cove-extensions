using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Scene;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private static void MapSceneEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/scene/{coveId}",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, CancellationToken ct)
                => SceneDetailAsync(
                    coveId, principal, targets, sceneCards, ct))
            .WithName("WhisparrSyncGetSceneDetail")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);

        endpoints.MapPost("/scene/{coveId}/add",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, IExtensionServiceScopeFactory scopes,
             CancellationToken ct)
                => AddSceneAsync(
                    coveId, principal, targets, sceneCards, scopes, ct))
            .WithName("WhisparrSyncAddScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/scene/{coveId}/monitor",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, CancellationToken ct)
                => MonitorSceneAsync(
                    coveId, principal, targets, sceneCards, ct))
            .WithName("WhisparrSyncMonitorScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/scene/{coveId}/unmonitor",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, CancellationToken ct)
                => UnmonitorSceneAsync(
                    coveId, principal, targets, sceneCards, ct))
            .WithName("WhisparrSyncUnmonitorScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/scene/{coveId}/exclude",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, CancellationToken ct)
                => ExcludeSceneAsync(
                    coveId, principal, targets, sceneCards, ct))
            .WithName("WhisparrSyncExcludeScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/scene/{coveId}/remove-exclusion",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, CancellationToken ct)
                => RemoveSceneExclusionAsync(
                    coveId, principal, targets, sceneCards, ct))
            .WithName("WhisparrSyncRemoveSceneExclusion")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/scene/{coveId}/search",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, CancellationToken ct)
                => SearchSceneNowAsync(
                    coveId, principal, targets, sceneCards, ct))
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
        var (resolved, refusal) = await ResolveSceneAsync(coveId, connected, sceneCards, ct).ConfigureAwait(false);
        if (resolved is not (var target, var remoteId))
        {
            return TypedResults.Ok(NothingWasSent(refusal) with { Source = connected?.Source });
        }

        if (await ReadSceneRowAsync(resolved, ct).ConfigureAwait(false) is not { } row
            || (await FindExclusionAsync(resolved, ct).ConfigureAwait(false)).Value is not { } exclusion)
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
}
