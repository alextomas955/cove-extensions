using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Scene;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapSceneEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(SceneDetailRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, CancellationToken ct)
                => SceneDetailAsync(
                    coveId, principal, targets, sceneCards, ct))
            .WithName("WhisparrSyncGetSceneDetail")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);

        endpoints.MapPost(SceneAddRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, IExtensionServiceScopeFactory scopes,
             CancellationToken ct)
                => AddSceneAsync(
                    coveId, principal, targets, sceneCards, scopes, ct))
            .WithName("WhisparrSyncAddScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(SceneMonitorRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, CancellationToken ct)
                => MonitorSceneAsync(
                    coveId, principal, targets, sceneCards, ct))
            .WithName("WhisparrSyncMonitorScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(SceneUnmonitorRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, CancellationToken ct)
                => UnmonitorSceneAsync(
                    coveId, principal, targets, sceneCards, ct))
            .WithName("WhisparrSyncUnmonitorScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(SceneExcludeRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, CancellationToken ct)
                => ExcludeSceneAsync(
                    coveId, principal, targets, sceneCards, ct))
            .WithName("WhisparrSyncExcludeScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(SceneRemoveExclusionRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, CancellationToken ct)
                => RemoveSceneExclusionAsync(
                    coveId, principal, targets, sceneCards, ct))
            .WithName("WhisparrSyncRemoveSceneExclusion")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(SceneSearchRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, CancellationToken ct)
                => SearchSceneNowAsync(
                    coveId, principal, targets, sceneCards, ct))
            .WithName("WhisparrSyncSearchScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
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
        if (!HasReadPermission(principal))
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
