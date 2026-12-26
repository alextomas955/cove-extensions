using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Missing;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapMissingCardEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(MissingSceneMonitorRoute,
            ([AsParameters] MissingSceneRoute scene, ICurrentPrincipalAccessor principal,
             [FromServices] IAuthorizationService authz, WhisparrAccess whisparr,
             MissingEntryAccess entry, CancellationToken ct)
                => MonitorMissingSceneAsync(scene, principal, authz, whisparr, entry, ct))
            .WithName("WhisparrSyncMonitorMissingScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(MissingSceneUnmonitorRoute,
            ([AsParameters] MissingSceneRoute scene, ICurrentPrincipalAccessor principal,
             [FromServices] IAuthorizationService authz, WhisparrAccess whisparr,
             MissingEntryAccess entry, CancellationToken ct)
                => UnmonitorMissingSceneAsync(scene, principal, authz, whisparr, entry, ct))
            .WithName("WhisparrSyncUnmonitorMissingScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(MissingSceneSearchRoute,
            ([AsParameters] MissingSceneRoute addressed, ICurrentPrincipalAccessor principal,
             [FromServices] IAuthorizationService authz, WhisparrAccess whisparr,
             [FromServices] InstanceCatalogueCache cache, CancellationToken ct)
                => SearchMissingSceneAsync(addressed, principal, authz, whisparr, cache, ct))
            .WithName("WhisparrSyncSearchMissingScene")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();
    }

    // Marks one catalogue scene as wanted without acquiring it: the scene add, with the
    // acquisition-suppressing flag from the constant every non-grabbing body reads.
    internal static async Task<Results<Ok<MissingSceneActionResult>, BadRequest, ForbiddenProblem>>
        MonitorMissingSceneAsync(
            MissingSceneRoute scene,
            ICurrentPrincipalAccessor principal,
            IAuthorizationService authz,
            WhisparrAccess whisparr,
            MissingEntryAccess entry,
            CancellationToken ct)
    {
        var (kind, coveId, providerSceneId) = scene;
        var route = new EntityRoute(kind, coveId);
        var (_, cache, work, _) = entry;
        var (_, scopes, _) = work;

        var log = whisparr.Log;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadEntity(route, out var owning) || !IsBoundedSceneId(providerSceneId))
        {
            return TypedResults.BadRequest();
        }

        if (!await CallerMayReadAsync(authz, principal, owning, coveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { Source: { } source } target)
        {
            return TypedResults.Ok(NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr));
        }

        if (await ExclusionRefusalAsync(
                new SceneVerbTarget(target, providerSceneId), selection: null, log, ct)
                .ConfigureAwait(false) is var excluded and not SceneRefusalKind.None)
        {
            return TypedResults.Ok(NothingWasSent(ActionRefusalFor(excluded)));
        }

        // The instance lists this tab's catalogue from its own rows, so a scene a reader can press
        // is normally one the instance already holds a row for, and marking it is a flip of that
        // row. Composing an add for it would ask the instance to create what it has, which it turns
        // down.
        if (await MarkHeldSceneRowAsync(
                new OwnedSceneAddress(owning, coveId, providerSceneId), monitored: true,
                target, source, entry, log, ct).ConfigureAwait(false) is { } marked)
        {
            return TypedResults.Ok(marked);
        }

        // The catalogue named no row for this scene, which is what the add registers.
        var defaults = await ReadAddDefaultsAsync(
            target, log, EntityRootThrough(scopes, target, FilesOfEntity(owning, coveId)), ct)
            .ConfigureAwait(false);
        if (defaults.Defaults is not { } composeWith)
        {
            return TypedResults.Ok(NothingWasSent(ActionRefusalFor(defaults.Refusal.Kind)) with
            {
                GoneChoice = defaults.Refusal.GoneChoice,
                LibraryPath = defaults.Refusal.LibraryPath,
            });
        }

        var added = await ContainedAsync(
            () => AddPastDateGateAsync(
                target.Instance, providerSceneId, monitored: true, composeWith, ct),
            target,
            log,
            ct).ConfigureAwait(false);

        // An add can give the instance a row the held copy does not list, and one whose answer did
        // not arrive may still have landed, so the next read reaches the instance.
        cache.Forget();

        return TypedResults.Ok(MarkedAs(MissingSceneState.Monitored, added));
    }

    // Stops the instance wanting one catalogue scene. Only a row the instance holds can be
    // unmonitored, so a scene it holds no row for is answered as not added and nothing is sent.
    internal static async Task<Results<Ok<MissingSceneActionResult>, BadRequest, ForbiddenProblem>>
        UnmonitorMissingSceneAsync(
            MissingSceneRoute scene,
            ICurrentPrincipalAccessor principal,
            IAuthorizationService authz,
            WhisparrAccess whisparr,
            MissingEntryAccess entry,
            CancellationToken ct)
    {
        var (kind, coveId, providerSceneId) = scene;
        var route = new EntityRoute(kind, coveId);

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadEntity(route, out var owning) || !IsBoundedSceneId(providerSceneId))
        {
            return TypedResults.BadRequest();
        }

        if (!await CallerMayReadAsync(authz, principal, owning, coveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { Source: { } source } target)
        {
            return TypedResults.Ok(NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr));
        }

        return TypedResults.Ok(
            await MarkHeldSceneRowAsync(
                    new OwnedSceneAddress(owning, coveId, providerSceneId), monitored: false,
                    target, source, entry, whisparr.Log, ct).ConfigureAwait(false)
                ?? new MissingSceneActionResult(
                    MissingSceneState.NotAdded, MissingSceneActionRefusal.None));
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
            MonitoringTarget target,
            MetadataSource source,
            MissingEntryAccess entry,
            ILogger log,
            CancellationToken ct)
    {
        var (owning, coveId, providerSceneId) = scene;
        var (_, cache, _, resolver) = entry;

        // Resolved as the tab resolves it, by name where the library stores no identifier. An entity
        // neither way identified has no catalogue to hold a row in, so the add is what registers the
        // scene.
        var identity = await resolver.ResolveAsync(owning, coveId, source, ct)
            .ConfigureAwait(false);
        if (identity.ProviderEntityId is not { Length: > 0 } foreignId)
        {
            return identity.WasReached
                ? null
                : NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr);
        }

        var answered = await InstanceCatalogueCache.ReadUnheldAsync(
            target.Instance, owning, foreignId, log, ct).ConfigureAwait(false);
        if (answered.Scenes is not { } scenes)
        {
            // An instance holding no entry for the entity holds no row for a scene under it, which
            // is the caller's to answer rather than this one's.
            return answered.Refusal == WhisparrCatalogueRefusal.EntityNotHeld
                ? null
                : NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr);
        }

        var row = scenes.FirstOrDefault(
            scene => string.Equals(
                scene.ProviderSceneId, providerSceneId, StringComparison.Ordinal));
        if (row is not { InstanceSceneId: > 0 })
        {
            return null;
        }

        var marked = await ContainedAsync(
            () => target.Instance.SetSceneMonitoredAsync(
                row.InstanceSceneId,
                monitored,
                ct),
            target,
            log,
            ct).ConfigureAwait(false);

        // The flip is a write, and one whose answer did not arrive may still have landed, so what the
        // instance now holds is its own to state on the next read.
        cache.Forget();

        return MarkedAs(
            monitored ? MissingSceneState.Monitored : MissingSceneState.Unmonitored, marked);
    }

    private static MissingSceneActionResult MarkedAs(
        MissingSceneState asked, WhisparrResponse? answered)
        => answered?.Outcome() is MonitorRefusalKind.None
            ? new MissingSceneActionResult(asked, MissingSceneActionRefusal.None)
            : NothingWasSent(
                ActionRefusalFor(answered?.Outcome() ?? MonitorRefusalKind.DidNotReachWhisparr));

    // The one verb on this surface that can make an instance download. The command names the
    // instance's own scene identifier and the browser holds only the provider's, so the scene is
    // read first.
    internal static async Task<Results<Ok<MissingSceneActionResult>, BadRequest, ForbiddenProblem>>
        SearchMissingSceneAsync(
            MissingSceneRoute addressed,
            ICurrentPrincipalAccessor principal,
            IAuthorizationService authz,
            WhisparrAccess whisparr,
            InstanceCatalogueCache cache,
            CancellationToken ct)
    {
        var (kind, coveId, providerSceneId) = addressed;
        var route = new EntityRoute(kind, coveId);
        var log = whisparr.Log;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadEntity(route, out var owning) || !IsBoundedSceneId(providerSceneId))
        {
            return TypedResults.BadRequest();
        }

        if (!await CallerMayReadAsync(authz, principal, owning, coveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { } target)
        {
            return TypedResults.Ok(NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr));
        }

        var resolved = new SceneVerbTarget(target, providerSceneId);
        var (scene, _) = await ReadSceneRowAsync(resolved, log, ct).ConfigureAwait(false);
        if (scene is null)
        {
            return TypedResults.Ok(NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr));
        }

        if (scene.State != MissingSceneState.NotAdded
            && await ExclusionRefusalAsync(resolved, selection: null, log, ct).ConfigureAwait(false)
                is var excluded and not SceneRefusalKind.None)
        {
            return TypedResults.Ok(NothingWasSent(ActionRefusalFor(excluded)));
        }

        var outcome = await SearchRowAsync(scene, target, log, ct).ConfigureAwait(false);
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
                SceneSearchOutcome.Confirmed
                    => new MissingSceneActionResult(scene.State, MissingSceneActionRefusal.None),
                SceneSearchOutcome.Unconfirmed
                    => new MissingSceneActionResult(
                        scene.State, MissingSceneActionRefusal.SearchNotConfirmed),
                SceneSearchOutcome.NoEntry
                    => new MissingSceneActionResult(
                        MissingSceneState.NotAdded,
                        MissingSceneActionRefusal.WhisparrHasNoEntryForScene),
                SceneSearchOutcome.DidNotReach
                    => NothingWasSent(MissingSceneActionRefusal.DidNotReachWhisparr),
                _ => NothingWasSent(MissingSceneActionRefusal.InstanceRefused),
            });
    }

    private static MissingSceneActionResult NothingWasSent(MissingSceneActionRefusal refusal)
        => new(MissingSceneState.StatusUnknown, refusal);

    private static MissingSceneActionRefusal ActionRefusalFor(SceneRefusalKind refusal)
        => refusal switch
        {
            SceneRefusalKind.SceneIsExcluded => MissingSceneActionRefusal.SceneIsExcluded,
            SceneRefusalKind.DidNotReachWhisparr => MissingSceneActionRefusal.DidNotReachWhisparr,
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal, "This refusal has no card refusal written down for it."),
        };

    private static MissingSceneActionRefusal ActionRefusalFor(MonitorRefusalKind refusal)
        => refusal switch
        {
            MonitorRefusalKind.NoQualityProfile
                => MissingSceneActionRefusal.InstanceOffersNoQualityProfile,
            MonitorRefusalKind.NoRootFolder
                => MissingSceneActionRefusal.InstanceOffersNoRootFolder,
            MonitorRefusalKind.NoAgreedRootForThisEntity
                => MissingSceneActionRefusal.NoAgreedRootForThisEntity,
            MonitorRefusalKind.NoRootFolderInThisLibraryPath
                => MissingSceneActionRefusal.NoRootFolderInThisLibraryPath,
            MonitorRefusalKind.ChosenQualityProfileGone
                => MissingSceneActionRefusal.ChosenQualityProfileGone,
            MonitorRefusalKind.ChosenRootFolderGone => MissingSceneActionRefusal.ChosenRootFolderGone,
            MonitorRefusalKind.DidNotReachWhisparr => MissingSceneActionRefusal.DidNotReachWhisparr,
            MonitorRefusalKind.InstanceRefused => MissingSceneActionRefusal.InstanceRefused,
            MonitorRefusalKind.AnswerTooLargeToRead => MissingSceneActionRefusal.AnswerTooLargeToRead,
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal, "This refusal has no card refusal written down for it."),
        };
}
