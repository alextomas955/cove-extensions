using System.Diagnostics;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Adding;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Scene;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

/// <summary>The routes of one card of the Missing tab.</summary>
internal static class MissingCardEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/missing/{providerSceneId}/monitor",
            ([AsParameters] MissingSceneRoute scene, ICurrentPrincipalAccessor principal,
             [FromServices] IAuthorizationService authz, WhisparrTargets targets,
             MissingEntryAccess entry, CancellationToken ct)
                => MonitorMissingSceneAsync(scene, principal, authz, targets, entry, ct))
            .WithName("WhisparrSyncMonitorMissingScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/missing/{providerSceneId}/unmonitor",
            ([AsParameters] MissingSceneRoute scene, ICurrentPrincipalAccessor principal,
             [FromServices] IAuthorizationService authz, WhisparrTargets targets,
             MissingEntryAccess entry, CancellationToken ct)
                => UnmonitorMissingSceneAsync(scene, principal, authz, targets, entry, ct))
            .WithName("WhisparrSyncUnmonitorMissingScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/missing/{providerSceneId}/search",
            ([AsParameters] MissingSceneRoute addressed, ICurrentPrincipalAccessor principal,
             [FromServices] IAuthorizationService authz, WhisparrTargets targets,
             [FromServices] InstanceCatalogueCache cache, CancellationToken ct)
                => SearchMissingSceneAsync(addressed, principal, authz, targets, cache, ct))
            .WithName("WhisparrSyncSearchMissingScene")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // Marks one catalogue scene as wanted without acquiring it: the scene add, with the
    // acquisition-suppressing flag from the constant every non-grabbing body reads.
    private static async Task<Results<Ok<MissingSceneActionResult>, BadRequest, ForbiddenProblem>>
        MonitorMissingSceneAsync(
            MissingSceneRoute scene,
            ICurrentPrincipalAccessor principal,
            IAuthorizationService authz,
            WhisparrTargets targets,
            MissingEntryAccess entry,
            CancellationToken ct)
    {
        var (kind, coveId, providerSceneId) = scene;
        var route = new EntityRoute(kind, coveId);
        var cache = entry.Cache;

        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        if (!RouteInput.TryReadEntity(route, out var owning) || !RouteInput.IsBoundedSceneId(providerSceneId))
        {
            return TypedResults.BadRequest();
        }

        if (!await EntityReach.CallerMayReadAsync(authz, principal, owning, coveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { Source: { } source } target)
        {
            return TypedResults.Ok(CardRefused(SceneRefusalKind.DidNotReachWhisparr));
        }

        if (await new SceneVerbTarget(target, providerSceneId)
                .ExclusionRefusalAsync(selection: null, ct)
                .ConfigureAwait(false) is var excluded and not SceneRefusalKind.None)
        {
            return TypedResults.Ok(CardRefused(excluded));
        }

        // The instance lists this tab's catalogue from its own rows, so a scene a reader can press
        // is normally one the instance already holds a row for, and marking it is a flip of that
        // row. Composing an add for it would ask the instance to create what it has, which it turns
        // down.
        if (await MarkHeldSceneRowAsync(
                new OwnedSceneAddress(owning, coveId, providerSceneId), monitored: true,
                target, source, entry, ct).ConfigureAwait(false) is { } marked)
        {
            return TypedResults.Ok(marked);
        }

        // The catalogue named no row for this scene, which is what the add registers.
        var defaults = await AddDefaultsResolver
            .ForEntityInRequestAsync(entry.Scopes, target, new MonitoredEntity(owning, coveId), ct)
            .ConfigureAwait(false);
        if (defaults.Value is not { } composeWith)
        {
            return TypedResults.Ok(CardRefused(SceneAnswers.RefusalFor(defaults.Refusal.Kind)) with
            {
                GoneQualityProfile = defaults.Refusal.GoneQualityProfile,
                LibraryPath = defaults.Refusal.LibraryPath,
            });
        }

        var added = await new SceneRegistrar(target)
            .AddAsync(providerSceneId, monitored: true, composeWith, folder: null, ct).ConfigureAwait(false);

        // An add can give the instance a row the held copy does not list, and one whose answer did
        // not arrive may still have landed, so the next read reaches the instance.
        cache.Forget();

        return TypedResults.Ok(MarkedAs(MissingSceneState.Monitored, added));
    }

    // Stops the instance wanting one catalogue scene. Only a row the instance holds can be
    // unmonitored, so a scene it holds no row for is answered as not added and nothing is sent.
    private static async Task<Results<Ok<MissingSceneActionResult>, BadRequest, ForbiddenProblem>>
        UnmonitorMissingSceneAsync(
            MissingSceneRoute scene,
            ICurrentPrincipalAccessor principal,
            IAuthorizationService authz,
            WhisparrTargets targets,
            MissingEntryAccess entry,
            CancellationToken ct)
    {
        var (kind, coveId, providerSceneId) = scene;
        var route = new EntityRoute(kind, coveId);

        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        if (!RouteInput.TryReadEntity(route, out var owning) || !RouteInput.IsBoundedSceneId(providerSceneId))
        {
            return TypedResults.BadRequest();
        }

        if (!await EntityReach.CallerMayReadAsync(authz, principal, owning, coveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { Source: { } source } target)
        {
            return TypedResults.Ok(CardRefused(SceneRefusalKind.DidNotReachWhisparr));
        }

        return TypedResults.Ok(
            await MarkHeldSceneRowAsync(
                    new OwnedSceneAddress(owning, coveId, providerSceneId), monitored: false,
                    target, source, entry, ct).ConfigureAwait(false)
                ?? new MissingSceneActionResult(
                    MissingSceneState.NotAdded, SceneRefusalKind.None, SearchIsWithWhisparr: false));
    }

    // Marks the row the instance already holds for this scene. The mark writes, so the row's id is
    // read from the instance as it stands now and not from the copy the tab was drawn from. That
    // copy can predate a row the instance gained since, and an add for that scene is turned down.
    //
    // Null answers one thing only: the catalogue arrived and named no row with a usable instance id
    // for this scene. Every other answer, a read that did not arrive included, is a result, so a
    // caller cannot read a failure as an absent row.
    private static async Task<MissingSceneActionResult?>
        MarkHeldSceneRowAsync(
            OwnedSceneAddress scene,
            bool monitored,
            WhisparrTarget target,
            MetadataSource source,
            MissingEntryAccess entry,
            CancellationToken ct)
    {
        var (owning, coveId, providerSceneId) = scene;
        var (_, _, _, cache, resolver) = entry;

        // Resolved as the tab resolves it, by name where the library stores no identifier. An entity
        // neither way identified has no catalogue to hold a row in, so the add is what registers the
        // scene.
        var identity = await resolver.ResolveAsync(owning, coveId, source, ct)
            .ConfigureAwait(false);
        if (identity.ProviderEntityId is not { Length: > 0 } foreignId)
        {
            return identity.WasReached
                ? null
                : CardRefused(SceneRefusalKind.DidNotReachWhisparr);
        }

        // Past the held copy, which can predate a row the instance gained since.
        var answered = await target.Instance.ReadEntityCatalogueAsync(owning, foreignId, ct)
            .ConfigureAwait(false);
        if (answered.Value is not { } scenes)
        {
            // An instance holding no entry for the entity holds no row for a scene under it, which
            // is the caller's to answer rather than this one's.
            return answered.NotFound
                ? null
                : CardRefused(SceneRefusalKind.DidNotReachWhisparr);
        }

        var row = scenes.FirstOrDefault(
            scene => string.Equals(
                scene.ProviderSceneId, providerSceneId, StringComparison.Ordinal));
        if (row?.InstanceSceneId is not { } sceneId)
        {
            return null;
        }

        var marked = target.Counted(
            await target.Instance.SetSceneMonitoredAsync(sceneId, monitored, ct).ConfigureAwait(false));

        // The flip is a write, and one whose answer did not arrive may still have landed, so what the
        // instance now holds is its own to state on the next read.
        cache.Forget();

        return MarkedAs(
            monitored ? MissingSceneState.Monitored : MissingSceneState.Unmonitored, marked);
    }

    private static MissingSceneActionResult MarkedAs(
        MissingSceneState asked, WhisparrAnswer answered)
        => answered.Taken
            ? new MissingSceneActionResult(asked, SceneRefusalKind.None, SearchIsWithWhisparr: false)
            : CardRefused(SceneAnswers.RefusalFor(Refusal.OfWrite(answered)));

    // The one verb on this surface that can make an instance download. The command names the
    // instance's own scene identifier and the browser holds only the provider's, so the scene is
    // read first.
    private static async Task<Results<Ok<MissingSceneActionResult>, BadRequest, ForbiddenProblem>>
        SearchMissingSceneAsync(
            MissingSceneRoute addressed,
            ICurrentPrincipalAccessor principal,
            IAuthorizationService authz,
            WhisparrTargets targets,
            InstanceCatalogueCache cache,
            CancellationToken ct)
    {
        var (kind, coveId, providerSceneId) = addressed;
        var route = new EntityRoute(kind, coveId);
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        if (!RouteInput.TryReadEntity(route, out var owning) || !RouteInput.IsBoundedSceneId(providerSceneId))
        {
            return TypedResults.BadRequest();
        }

        if (!await EntityReach.CallerMayReadAsync(authz, principal, owning, coveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(CardRefused(SceneRefusalKind.DidNotReachWhisparr));
        }

        var resolved = new SceneVerbTarget(target, providerSceneId);
        if (await resolved.ReadRowAsync(ct).ConfigureAwait(false) is not { } scene)
        {
            return TypedResults.Ok(CardRefused(SceneRefusalKind.DidNotReachWhisparr));
        }

        if (scene.State != MissingSceneState.NotAdded
            && await resolved.ExclusionRefusalAsync(selection: null, ct).ConfigureAwait(false)
                is var excluded and not SceneRefusalKind.None)
        {
            return TypedResults.Ok(CardRefused(excluded));
        }

        var outcome = await SceneSearch.SearchRowAsync(scene, target, ct).ConfigureAwait(false);
        if (outcome == SceneSearchOutcome.NoEntry)
        {
            // The held copy names a scene Whisparr no longer holds, so the next read reaches the
            // instance.
            cache.Forget();
        }

        // The state read off the scene's own row. A search changes what the instance is looking for
        // and not what it holds.
        return TypedResults.Ok(
            outcome switch
            {
                SceneSearchOutcome.Confirmed or SceneSearchOutcome.Unconfirmed
                    => new MissingSceneActionResult(
                        scene.State,
                        SceneRefusalKind.None,
                        SearchIsWithWhisparr: outcome is SceneSearchOutcome.Confirmed),
                SceneSearchOutcome.NoEntry
                    => new MissingSceneActionResult(
                        MissingSceneState.NotAdded,
                        SceneRefusalKind.WhisparrHasNoEntryForScene,
                        SearchIsWithWhisparr: false),
                SceneSearchOutcome.DidNotReach => CardRefused(SceneRefusalKind.DidNotReachWhisparr),
                SceneSearchOutcome.Declined => CardRefused(SceneRefusalKind.InstanceRefused),
                _ => throw new UnreachableException(),
            });
    }

    private static MissingSceneActionResult CardRefused(SceneRefusalKind refusal)
        => new(MissingSceneState.StatusUnknown, refusal, SearchIsWithWhisparr: false);
}
