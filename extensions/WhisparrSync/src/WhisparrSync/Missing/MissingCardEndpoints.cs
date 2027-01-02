using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Adding;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Releases;
using WhisparrSync.Scene;
using WhisparrSync.Setup;

namespace WhisparrSync.Missing;

/// <summary>
/// The one catalogue scene a route names, under the entity whose tab listed it. The identifier is
/// the provider's, not Whisparr's own.
/// </summary>
internal sealed record MissingSceneRoute(string Kind, int CoveId, string ProviderSceneId);

internal sealed class MissingCardEndpoints(
    IAuthorizationService authz,
    WhisparrTargets targets,
    IExtensionServiceScopeFactory scopes,
    MissingIdentityResolver identities,
    SceneReleases releases,
    InstanceCatalogueCache cache)
{
    private SceneReleases Releases => releases;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/missing/{providerSceneId}/monitor",
            ([AsParameters] MissingSceneRoute scene, bool? anyway, ICurrentPrincipalAccessor principal,
             MissingCardEndpoints cards, CancellationToken ct)
                => cards.ActAsync(
                    scene,
                    principal,
                    (verb, owning, actCt) => cards.MonitorAsync(verb, owning, principal, anyway ?? false, actCt),
                    ct))
            .WithName("WhisparrSyncMonitorMissingScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/missing/{providerSceneId}/unmonitor",
            ([AsParameters] MissingSceneRoute scene, ICurrentPrincipalAccessor principal,
             MissingCardEndpoints cards, CancellationToken ct)
                => cards.ActAsync(scene, principal, cards.UnmonitorAsync, ct))
            .WithName("WhisparrSyncUnmonitorMissingScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/missing/{providerSceneId}/search",
            ([AsParameters] MissingSceneRoute scene, bool? anyway, ICurrentPrincipalAccessor principal,
             MissingCardEndpoints cards, CancellationToken ct)
                => cards.ActAsync(
                    scene,
                    principal,
                    (verb, _, actCt) => cards.SearchAsync(verb, principal, anyway ?? false, actCt),
                    ct))
            .WithName("WhisparrSyncSearchMissingScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/missing/{providerSceneId}/find-releases",
            ([AsParameters] MissingSceneRoute scene, bool? add, ICurrentPrincipalAccessor principal,
             MissingCardEndpoints cards, CancellationToken ct)
                => cards.AnswerAsync(
                    scene,
                    principal,
                    (verb, owning, actCt) => cards.FindReleasesAsync(verb, owning, principal, add ?? false, actCt),
                    refusal => new ReleaseSearchStarted(refusal),
                    ct))
            .WithName("WhisparrSyncFindMissingSceneReleases")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();

        endpoints.MapGet("/entity/{kind}/{coveId}/missing/{providerSceneId}/releases",
            ([AsParameters] MissingSceneRoute scene, ICurrentPrincipalAccessor principal,
             MissingCardEndpoints cards, CancellationToken ct)
                => cards.AnswerAsync(
                    scene,
                    principal,
                    (verb, _, actCt) => cards.ReadReleasesAsync(verb, principal, actCt),
                    refusal => SceneReleases.Failed(refusal.Kind),
                    ct))
            .WithName("WhisparrSyncGetMissingSceneReleases")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use);

        endpoints.MapPost("/entity/{kind}/{coveId}/missing/{providerSceneId}/download-release",
            ([AsParameters] MissingSceneRoute scene, ReleaseDownloadRequest request,
             ICurrentPrincipalAccessor principal, MissingCardEndpoints cards, CancellationToken ct)
                => cards.AnswerAsync(
                    scene,
                    principal,
                    (verb, _, actCt) => cards.Releases.DownloadAsync(verb, request, principal.Current, actCt),
                    refusal => SceneReleases.Refused(refusal.Kind),
                    ct))
            .WithName("WhisparrSyncDownloadMissingSceneRelease")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/missing/{providerSceneId}/exclude",
            ([AsParameters] MissingSceneRoute scene, ICurrentPrincipalAccessor principal,
             MissingCardEndpoints cards, CancellationToken ct)
                => cards.ActAsync(scene, principal, cards.ExcludeAsync, ct))
            .WithName("WhisparrSyncExcludeMissingScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/missing/{providerSceneId}/remove-exclusion",
            ([AsParameters] MissingSceneRoute scene, ICurrentPrincipalAccessor principal,
             MissingCardEndpoints cards, CancellationToken ct)
                => cards.ActAsync(scene, principal, RemoveExclusionAsync, ct))
            .WithName("WhisparrSyncRemoveMissingSceneExclusion")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/missing/{providerSceneId}/remove-download",
            ([AsParameters] MissingSceneRoute scene, ICurrentPrincipalAccessor principal,
             MissingCardEndpoints cards, CancellationToken ct)
                => cards.AnswerAsync(
                    scene,
                    principal,
                    (verb, owning, actCt) => cards.RemoveDownloadsAsync(verb, owning, principal, actCt),
                    SceneDownloadRemoval.NothingChanged,
                    ct))
            .WithName("WhisparrSyncRemoveMissingSceneDownload")
            .RequireCovePermission(PermissionMode.All, RoutePermissions.RemoveDownloads)
            .RequiresSetup();
    }

    private Task<Results<Ok<MissingSceneActionResult>, BadRequest, ForbiddenProblem>> ActAsync(
        MissingSceneRoute scene,
        ICurrentPrincipalAccessor principal,
        Func<SceneVerbTarget, MonitoredEntity, CancellationToken, Task<MissingSceneActionResult>> act,
        CancellationToken ct)
        => AnswerAsync(scene, principal, act, CardRefused, ct);

    private async Task<Results<Ok<TAnswer>, BadRequest, ForbiddenProblem>> AnswerAsync<TAnswer>(
        MissingSceneRoute scene,
        ICurrentPrincipalAccessor principal,
        Func<SceneVerbTarget, MonitoredEntity, CancellationToken, Task<TAnswer>> act,
        Func<Refusal, TAnswer> refused,
        CancellationToken ct)
    {
        var (kind, coveId, providerSceneId) = scene;
        if (!RouteInput.TryReadEntity(new EntityRoute(kind, coveId), out var owning)
            || !RouteInput.IsBoundedSceneId(providerSceneId))
        {
            return TypedResults.BadRequest();
        }

        if (!await EntityReach.MayReadAsync(authz, principal.Current, owning, coveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        return TypedResults.Ok(await targets.ResolveAsync(ct).ConfigureAwait(false) is { } target
            ? await act(
                new SceneVerbTarget(target, providerSceneId), new MonitoredEntity(owning, coveId), ct)
                .ConfigureAwait(false)
            : refused(RefusalKind.DidNotReachWhisparr));
    }

    private async Task<MissingSceneActionResult> MonitorAsync(
        SceneVerbTarget scene,
        MonitoredEntity owning,
        ICurrentPrincipalAccessor principal,
        bool anyway,
        CancellationToken ct)
    {
        if (scene.Target.Source is null)
        {
            return CardRefused(RefusalKind.DidNotReachWhisparr);
        }

        if (!anyway && await OwnedCopyOfAsync(scene, principal, ct).ConfigureAwait(false) is { } owned)
        {
            return owned;
        }

        // Read after the fingerprints: the user can exclude the scene while the source is slow.
        if (await scene.ExclusionRefusalAsync(selection: null, ct).ConfigureAwait(false)
            is var excluded and not RefusalKind.None)
        {
            return CardRefused(excluded);
        }

        // Whisparr normally holds a row for a scene this tab lists, so marking it changes that
        // row's flag. It turns down an add for a scene it already has.
        if (await MarkHeldRowAsync(scene, monitored: true, ct).ConfigureAwait(false) is { } marked)
        {
            return marked;
        }

        var defaults = await AddDefaultsResolver
            .ForEntityInRequestAsync(scopes, scene.Target, owning, ct)
            .ConfigureAwait(false);
        if (defaults.Value is not { } composeWith)
        {
            return CardRefused(defaults.Refusal);
        }

        var added = await new SceneRegistrar(scene.Target)
            .AddAsync(scene.RemoteId, monitored: true, composeWith, folder: null, ct).ConfigureAwait(false);

        try
        {
            return added is { Taken: true, Entry: { Monitored: false, EntityId: var sceneId } }
                ? MarkedAs(WhisparrEntityState.Monitored, await SceneWrites.SettlePressAsync(
                    scene.Target,
                    new SceneWrite(sceneId, scene.RemoteId, SceneSetting.Monitored(true))).ConfigureAwait(false))
                : MarkedAs(WhisparrEntityState.Monitored, Refusal.OfWrite(added));
        }
        finally
        {
            // An add whose answer did not arrive may still have been made, so the next read goes to
            // Whisparr.
            cache.Forget();
        }
    }

    // Only a row Whisparr holds can be unmonitored, so a scene with none is answered as not added
    // and nothing is sent.
    private async Task<MissingSceneActionResult> UnmonitorAsync(
        SceneVerbTarget scene, MonitoredEntity _, CancellationToken ct)
    {
        if (scene.Target.Source is null)
        {
            return CardRefused(RefusalKind.DidNotReachWhisparr);
        }

        return await MarkHeldRowAsync(scene, monitored: false, ct).ConfigureAwait(false)
            ?? new MissingSceneActionResult(WhisparrEntityState.NotAdded, RefusalKind.None);
    }

    // The row is read from Whisparr as it stands now. The copy the tab was drawn from can predate a
    // row Whisparr gained since, and an add for that scene is turned down.
    //
    // Null answers one thing only: Whisparr names no row with a usable id for this scene. A read
    // that did not arrive is a result, so a caller cannot take a failure for an absent row.
    private async Task<MissingSceneActionResult?> MarkHeldRowAsync(
        SceneVerbTarget scene, bool monitored, CancellationToken ct)
    {
        if (await scene.ReadRowAsync(ct).ConfigureAwait(false) is not { } row)
        {
            return CardRefused(RefusalKind.DidNotReachWhisparr);
        }

        if (row.InstanceId is not { } sceneId)
        {
            return null;
        }

        var refusal = await scene.SetMonitoredAsync(sceneId, monitored, followsImport: true, ct)
            .ConfigureAwait(false);

        // A write whose answer did not arrive may still have been made.
        cache.Forget();

        return MarkedAs(
            monitored ? WhisparrEntityState.Monitored : WhisparrEntityState.Unmonitored, refusal);
    }

    private static MissingSceneActionResult MarkedAs(WhisparrEntityState asked, Refusal refusal)
        => refusal.Kind is RefusalKind.None
            ? new MissingSceneActionResult(asked, RefusalKind.None)
            : CardRefused(refusal);

    // The one action here that can make Whisparr download. The command names Whisparr's own scene
    // id and the browser holds only the provider's, so the scene is read first.
    private async Task<MissingSceneActionResult> SearchAsync(
        SceneVerbTarget scene, ICurrentPrincipalAccessor principal, bool anyway, CancellationToken ct)
    {
        if (await scene.ReadRowAsync(ct).ConfigureAwait(false) is not { } row)
        {
            return CardRefused(RefusalKind.DidNotReachWhisparr);
        }

        if (row.State != WhisparrEntityState.NotAdded)
        {
            if (!anyway && await OwnedCopyOfAsync(scene, principal, ct).ConfigureAwait(false) is { } owned)
            {
                return owned;
            }

            if (await scene.ExclusionRefusalAsync(selection: null, ct).ConfigureAwait(false)
                is var excluded and not RefusalKind.None)
            {
                return CardRefused(excluded);
            }
        }

        var refusal = await SceneSearch.SearchRowAsync(row, scene.Target, ct).ConfigureAwait(false);
        if (refusal is RefusalKind.WhisparrHasNoEntryForScene)
        {
            // The held copy names a scene Whisparr no longer holds.
            cache.Forget();
        }

        // The state read before the search, because a search does not change it.
        return refusal is RefusalKind.None or RefusalKind.WhisparrHasNoEntryForScene
            ? new MissingSceneActionResult(row.State, refusal)
            : CardRefused(refusal);
    }

    private async Task<ReleaseSearchStarted> FindReleasesAsync(
        SceneVerbTarget scene,
        MonitoredEntity owning,
        ICurrentPrincipalAccessor principal,
        bool mayAdd,
        CancellationToken ct)
    {
        return new ReleaseSearchStarted(
            await Releases
                .StartAsync(scene, EntityAuthorization.Snapshot(principal.Current), mayAdd ? AddAsync : null, ct)
                .ConfigureAwait(false));

        async Task<Refusal> AddAsync(CancellationToken addCt)
        {
            var defaults = await AddDefaultsResolver
                .ForEntityInRequestAsync(scopes, scene.Target, owning, addCt).ConfigureAwait(false);
            if (defaults.Value is not { } composeWith)
            {
                return defaults.Refusal;
            }

            try
            {
                return Refusal.OfWrite(await new SceneRegistrar(scene.Target)
                    .AddAsync(scene.RemoteId, monitored: false, composeWith, folder: null, addCt)
                    .ConfigureAwait(false));
            }
            finally
            {
                cache.Forget();
            }
        }
    }

    private async Task<FoundReleasesView> ReadReleasesAsync(
        SceneVerbTarget scene, ICurrentPrincipalAccessor principal, CancellationToken ct)
    {
        var view = Releases.Read(scene);

        // Once for a list, and not while the page waits for one.
        return view.Stage is ReleaseSearchStage.Found
            && await OwnedCopyOfAsync(scene, principal, ct).ConfigureAwait(false) is { } owned
                ? view with { LibraryMayHaveScene = true, OwnedCopy = owned.OwnedCopy }
                : view;
    }

    private async Task<MissingSceneActionResult> ExcludeAsync(
        SceneVerbTarget scene, MonitoredEntity _, CancellationToken ct)
    {
        if (scene.Target.Source is null)
        {
            return CardRefused(RefusalKind.DidNotReachWhisparr);
        }

        var refusal = await scene.ExcludeAsync(title: null, ct).ConfigureAwait(false);

        // The scene is unmonitored first, so that write can have been made where the next was not.
        cache.Forget();

        return refusal.Kind is RefusalKind.None or RefusalKind.SceneIsAlreadyExcluded
            ? new MissingSceneActionResult(
                WhisparrEntityState.Excluded, RefusalKind.None)
            : CardRefused(refusal);
    }

    // It deletes data, and the scene comes from the address. So the account must see every video that the
    // library has of the scene, and the scene must be one of the studio or performer that was checked.
    private async Task<DownloadRemovalResult> RemoveDownloadsAsync(
        SceneVerbTarget scene, MonitoredEntity owning, ICurrentPrincipalAccessor principal, CancellationToken ct)
    {
        if (scene.Target.Source is not { } source)
        {
            return SceneDownloadRemoval.NothingChanged(RefusalKind.DidNotReachWhisparr);
        }

        if (!await MaySeeVideosOfAsync(scene.RemoteId, source, principal.Current, ct).ConfigureAwait(false))
        {
            return SceneDownloadRemoval.NothingChanged(RefusalKind.CallerMayNotReachThisEntity);
        }

        var identity = await identities.ResolveAsync(owning.Kind, owning.CoveId, source, ct).ConfigureAwait(false);
        if (identity.ProviderEntityId is not { } owningId)
        {
            return SceneDownloadRemoval.NothingChanged(identity.ActionRefusal);
        }

        try
        {
            return await SceneDownloadRemoval.RunAsync(scene, row => row.IsOf(owning.Kind, owningId), ct)
                .ConfigureAwait(false);
        }
        finally
        {
            // The scene is unmonitored first, and can be so where the answer to that was lost.
            cache.Forget();
        }
    }

    // Found as System, because a read as the caller leaves out the videos that Cove hides from the account.
    // True where the library has none.
    private async Task<bool> MaySeeVideosOfAsync(
        string remoteId, MetadataSource source, CovePrincipal? caller, CancellationToken ct)
    {
        var videos = await RunAsSystem.RunInSystemScopeAsync(
                scopes,
                services => services.GetRequiredService<OwnedScenePort>()
                    .ReadVideosOfAsync(IdentityEndpoint.StandardFor(source), remoteId, ct))
            .ConfigureAwait(false);

        var allowed = await EntityAuthorization.AllowedOnlyAsync(
                authz, caller, EntityKinds.Video, Permissions.VideosRead, videos, ct)
            .ConfigureAwait(false);
        return allowed.Count == videos.Length;
    }

    // The state is the row's own, because a scene that was excluded in Whisparr can still be
    // monitored there.
    private static async Task<MissingSceneActionResult> RemoveExclusionAsync(
        SceneVerbTarget scene, MonitoredEntity _, CancellationToken ct)
    {
        if (scene.Target.Source is null)
        {
            return CardRefused(RefusalKind.DidNotReachWhisparr);
        }

        var refusal = await scene.RemoveExclusionAsync(ct).ConfigureAwait(false);
        if (refusal.Kind is not (RefusalKind.None or RefusalKind.SceneIsNotExcluded))
        {
            return CardRefused(refusal);
        }

        var row = await scene.ReadRowAsync(ct).ConfigureAwait(false);
        return new MissingSceneActionResult(
            row?.State ?? WhisparrEntityState.StatusUnknown, RefusalKind.None);
    }

    // Null where the press goes on. The videos are found as System, so the press also stops for one
    // that the caller may not see, and then the answer names none.
    private async Task<MissingSceneActionResult?> OwnedCopyOfAsync(
        SceneVerbTarget scene, ICurrentPrincipalAccessor principal, CancellationToken ct)
    {
        if (scene.Target.Source is not { } source)
        {
            return null;
        }

        var caller = principal.Current;
        var copy = await RunAsSystem.RunInSystemScopeAsync(
                scopes,
                services => services.GetRequiredService<OwnedCopies>().OfAsync(
                    source,
                    scene.RemoteId,
                    (videos, checkCt) => EntityAuthorization.AllowedOnlyAsync(
                        authz, caller, EntityKinds.Video, Permissions.VideosRead, videos, checkCt),
                    ct))
            .ConfigureAwait(false);

        if (copy is null)
        {
            return null;
        }

        return CardRefused(RefusalKind.LibraryMayHaveScene) with
        {
            OwnedCopy = copy.Named is { } named ? new MissingOwnedCopy(named.VideoId, named.Title) : null,
        };
    }

    private static MissingSceneActionResult CardRefused(Refusal refusal)
        => new(WhisparrEntityState.StatusUnknown, refusal);
}
