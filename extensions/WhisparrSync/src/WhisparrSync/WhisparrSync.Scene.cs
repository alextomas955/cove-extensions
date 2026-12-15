using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Missing;
using WhisparrSync.Scene;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapSceneEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(SceneDetailRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrAccess whisparr,
             ILibraryCardIdentityPort sceneCards, CancellationToken ct)
                => SceneDetailAsync(
                    coveId, principal, whisparr, sceneCards, ct))
            .WithName("WhisparrSyncGetSceneDetail")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);

        endpoints.MapPost(SceneAddRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrAccess whisparr,
             ILibraryCardIdentityPort sceneCards, IServiceScopeFactory scopes,
             CancellationToken ct)
                => AddSceneAsync(
                    coveId, principal, whisparr, sceneCards, scopes, ct))
            .WithName("WhisparrSyncAddScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(SceneMonitorRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrAccess whisparr,
             ILibraryCardIdentityPort sceneCards, CancellationToken ct)
                => MonitorSceneAsync(
                    coveId, principal, whisparr, sceneCards, ct))
            .WithName("WhisparrSyncMonitorScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(SceneUnmonitorRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrAccess whisparr,
             ILibraryCardIdentityPort sceneCards, CancellationToken ct)
                => UnmonitorSceneAsync(
                    coveId, principal, whisparr, sceneCards, ct))
            .WithName("WhisparrSyncUnmonitorScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(SceneExcludeRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrAccess whisparr,
             ILibraryCardIdentityPort sceneCards, CancellationToken ct)
                => ExcludeSceneAsync(
                    coveId, principal, whisparr, sceneCards, ct))
            .WithName("WhisparrSyncExcludeScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(SceneRemoveExclusionRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrAccess whisparr,
             ILibraryCardIdentityPort sceneCards, CancellationToken ct)
                => RemoveSceneExclusionAsync(
                    coveId, principal, whisparr, sceneCards, ct))
            .WithName("WhisparrSyncRemoveSceneExclusion")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(SceneSearchRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrAccess whisparr,
             ILibraryCardIdentityPort sceneCards, CancellationToken ct)
                => SearchSceneNowAsync(
                    coveId, principal, whisparr, sceneCards, ct))
            .WithName("WhisparrSyncSearchScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();
    }

    // Nothing is cached, so what the tab states is what the instance held at that moment.
    // The exclusion list is read as well as the scene, because the state vocabulary tests exclusion
    // first: an unread list would let an excluded scene read as monitored, so a list that answered
    // nothing refuses the whole read.
    internal static async Task<Results<Ok<SceneDetailView>, BadRequest, ForbiddenProblem>>
        SceneDetailAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            ILibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        var log = whisparr.Log;

        if (!HasReadPermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (coveId < 1)
        {
            return TypedResults.BadRequest();
        }

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { } target)
        {
            return TypedResults.Ok(NothingWasSent(SceneRefusalKind.NoInstanceConnected));
        }

        if (target.Source is not { } source)
        {
            return TypedResults.Ok(NothingWasSent(SceneRefusalKind.DidNotReachWhisparr));
        }

        var identity = await sceneCards.ResolveOneAsync(coveId, source, ct)
            .ConfigureAwait(false);
        if (identity.RemoteId is not { } remoteId)
        {
            return TypedResults.Ok(NothingWasSent(identity.Refusal) with { Source = source });
        }

        var answered = await ContainedAsync(
            () => target.Instance.ReadSceneByRemoteIdAsync(
                remoteId, ct),
            target,
            log,
            ct).ConfigureAwait(false);
        if (answered is null)
        {
            return TypedResults.Ok(NothingWasSent(SceneRefusalKind.DidNotReachWhisparr));
        }

        var excluded = await FindExclusionAsync(
            new SceneVerbTarget(target, remoteId), log, ct).ConfigureAwait(false);
        if (!excluded.ReadCompleted)
        {
            return TypedResults.Ok(NothingWasSent(SceneRefusalKind.DidNotReachWhisparr));
        }

        // A profile read that answers nothing is not a failed tab: the scene's own facts stand.
        var profiles = await ContainedAsync(
            () => target.Instance.ReadQualityProfilesAsync(ct),
            target,
            log,
            ct).ConfigureAwait(false);

        var coveFolder = await sceneCards.FolderOfAsync(coveId, ct).ConfigureAwait(false);
        var view = SceneDetailProjector.Project(
            answered,
            profiles,
            excluded: excluded.ExclusionId is not null,
            coveHoldsAFile: coveFolder is not null);
        if (view.Refusal is not SceneRefusalKind.None
            || SceneRowProjector.ReadRow(answered).InstanceId is not { } sceneId)
        {
            return TypedResults.Ok(view);
        }

        var downloads = await SceneDownloadReading.ReadAsync(
            target.Instance, target.Binding, [sceneId], log, ct).ConfigureAwait(false);

        return TypedResults.Ok(view with
        {
            Download = downloads.GetValueOrDefault(sceneId),
            WhisparrUrl = WhisparrWebPage.Scene(target.Binding.BaseAddress, sceneId),
        });
    }
}
