using System.Diagnostics;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Composes the scene add with the acquisition-suppressing flag set, so the instance is asked
    // to look for nothing.
    private static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        AddSceneAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            LibraryCardIdentityPort sceneCards,
            IExtensionServiceScopeFactory scopes,
            CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (coveId < 1)
        {
            return TypedResults.BadRequest();
        }

        var connected = await targets.ResolveAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(
            await AddSceneResolvedAsync(
                coveId, connected, selection: null, sceneCards, scopes, ct)
                .ConfigureAwait(false));
    }

    // Reached by the route once it has checked the tier, and by a batch run that carries no
    // principal of its own. With known and selection supplied neither the instance nor the
    // exclusion list is read again, so a selection costs one read of each rather than one per scene.
    private static async Task<SceneActionResult> AddSceneResolvedAsync(
        int coveId,
        WhisparrTarget? connected,
        WhisparrAnswer<IReadOnlySet<string>>? selection,
        LibraryCardIdentityPort sceneCards,
        IExtensionServiceScopeFactory scopes,
        CancellationToken ct)
    {
        var (ground, refusal) = await GroundSceneVerbAsync(
            coveId, connected, sceneCards, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return ActionRefused(refusal);
        }

        if (await ExclusionRefusalAsync(ground.Resolved, selection, ct).ConfigureAwait(false)
            is var excluded and not SceneRefusalKind.None)
        {
            return ActionRefused(excluded);
        }

        if (ground.Row.State != MissingSceneState.NotAdded)
        {
            return ActionRefused(SceneRefusalKind.WhisparrAlreadyHoldsThisScene);
        }

        var target = ground.Resolved.Target;

        // The indexer list is not read and no verb is refused for it: an absent indexer is the
        // instance's own business.
        //
        // The root is counted over this scene's own files rather than its studio's.
        var defaults = await AddDefaultsResolver.ForVideoInRequestAsync(scopes, target, coveId, ct)
            .ConfigureAwait(false);
        if (defaults.Value is not { } composeWith)
        {
            return ActionRefused(defaults.Refusal);
        }

        var added = target.Counted(
            await AddPastDateGateAsync(
                target.Instance, ground.Resolved.RemoteId, monitored: false, composeWith, folder: null, ct)
                .ConfigureAwait(false));

        return Classified(added);
    }

    // Sets the monitored flag and nothing else. The instance is asked to look for nothing now.
    private static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        MonitorSceneAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            LibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (coveId < 1)
        {
            return TypedResults.BadRequest();
        }

        var connected = await targets.ResolveAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(
            await SetSceneMonitoringResolvedAsync(
                monitored: true, coveId, connected, selection: null, sceneCards, ct)
                .ConfigureAwait(false));
    }

    // Governs what the instance takes from here on and retracts nothing already downloaded.
    private static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        UnmonitorSceneAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            LibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (coveId < 1)
        {
            return TypedResults.BadRequest();
        }

        var connected = await targets.ResolveAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(
            await SetSceneMonitoringResolvedAsync(
                monitored: false, coveId, connected, selection: null, sceneCards, ct)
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
            LibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (coveId < 1)
        {
            return TypedResults.BadRequest();
        }

        var connected = await targets.ResolveAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(
            await ExcludeSceneResolvedAsync(
                coveId, connected, selection: null, sceneCards, ct)
                .ConfigureAwait(false));
    }

    // With selection supplied, what the instance holds is not read again, so a selection costs one
    // read of it rather than one per scene.
    private static async Task<SceneActionResult> ExcludeSceneResolvedAsync(
        int coveId,
        WhisparrTarget? connected,
        IReadOnlyDictionary<string, WhisparrHeldCard>? selection,
        LibraryCardIdentityPort sceneCards,
        CancellationToken ct)
    {
        var (ground, refusal) = await GroundExclusionVerbAsync(
            coveId, connected, sceneCards, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return ActionRefused(refusal);
        }

        var target = ground.Resolved.Target;
        var remoteId = ground.Resolved.RemoteId;
        if ((selection ?? await ReadHeldScenesAsync([remoteId], target, ct).ConfigureAwait(false))
            is not { } held)
        {
            return ActionRefused(SceneRefusalKind.DidNotReachWhisparr);
        }

        var excludedByAPerson = ground.Held.ByAPerson;

        // Unmonitored first: a failure after it leaves a scene that downloads nothing by itself and
        // still offers Exclude, where an excluded scene offers no way to unmonitor it.
        if (held.TryGetValue(remoteId, out var card) && card.Monitored is not false)
        {
            var unmonitored = await SetHeldSceneMonitoredAsync(
                card.InstanceId, monitored: false, target, ct).ConfigureAwait(false);
            if (excludedByAPerson || unmonitored.Refusal is not SceneRefusalKind.None)
            {
                return unmonitored;
            }
        }
        else if (excludedByAPerson)
        {
            return ActionRefused(SceneRefusalKind.SceneIsAlreadyExcluded);
        }

        var title = await sceneCards.TitleOfAsync(coveId, ct).ConfigureAwait(false);

        var excluded = target.Counted(
            await (ground.Held.ExclusionId is { } exclusionId
                ? target.Instance.TakeOverSceneExclusionAsync(exclusionId, remoteId, title, ct)
                : target.Instance.AddSceneExclusionAsync(remoteId, title, ct)).ConfigureAwait(false));

        return Classified(excluded);
    }

    // The exclusion is addressed by the exclusion row's own identifier, so the list is read first.
    // A list naming no exclusion for the scene leaves it in the state asked for, so nothing is sent.
    private static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        RemoveSceneExclusionAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            LibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (coveId < 1)
        {
            return TypedResults.BadRequest();
        }

        var connected = await targets.ResolveAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(
            await RemoveSceneExclusionResolvedAsync(
                coveId, connected, sceneCards, ct)
                .ConfigureAwait(false));
    }

    private static async Task<SceneActionResult> RemoveSceneExclusionResolvedAsync(
        int coveId,
        WhisparrTarget? connected,
        LibraryCardIdentityPort sceneCards,
        CancellationToken ct)
    {
        var (ground, refusal) = await GroundExclusionVerbAsync(
            coveId, connected, sceneCards, ct)
            .ConfigureAwait(false);
        if (ground is null)
        {
            return ActionRefused(refusal);
        }

        if (ground.Held.ExclusionId is not { } exclusionId)
        {
            return ActionRefused(SceneRefusalKind.SceneIsNotExcluded);
        }

        var removed = ground.Resolved.Target.Counted(
            await ground.Resolved.Target.Instance.RemoveSceneExclusionAsync(exclusionId, ct)
                .ConfigureAwait(false));

        return Classified(removed);
    }

    // The one verb on this surface that can make an instance download.
    // The answer claims only that the instance holds the command, read back by the command's own
    // identifier. Nothing here waits for a download, reads a queue, or says a release was taken.
    private static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        SearchSceneNowAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            LibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (coveId < 1)
        {
            return TypedResults.BadRequest();
        }

        var connected = await targets.ResolveAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(
            await SearchSceneResolvedAsync(
                coveId, connected, selection: null, monitoredOnly: false, sceneCards, ct)
                .ConfigureAwait(false));
    }

    // monitoredOnly is a selection's scope rather than the instance's: a selection searches only the
    // scenes the instance monitors, so its cost outside Cove stays bounded by what the reader
    // already asked the instance to want. One scene is searched whatever its flag, as the instance
    // runs a search posted through its API either way.
    private static async Task<SceneActionResult> SearchSceneResolvedAsync(
        int coveId,
        WhisparrTarget? connected,
        WhisparrAnswer<IReadOnlySet<string>>? selection,
        bool monitoredOnly,
        LibraryCardIdentityPort sceneCards,
        CancellationToken ct)
    {
        var (ground, refusal) = await GroundSceneVerbAsync(
            coveId, connected, sceneCards, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return ActionRefused(refusal);
        }

        if (await ExclusionRefusalAsync(ground.Resolved, selection, ct).ConfigureAwait(false)
            is var excluded and not SceneRefusalKind.None)
        {
            return ActionRefused(excluded);
        }

        if (monitoredOnly && ground.Row.State == MissingSceneState.Unmonitored)
        {
            return ActionRefused(SceneRefusalKind.WhisparrIsNotMonitoringThisScene);
        }

        return await SearchRowAsync(ground.Row, ground.Resolved.Target, ct)
                .ConfigureAwait(false) switch
        {
            SceneSearchOutcome.Confirmed
                => new SceneActionResult(SceneRefusalKind.None, SearchIsWithWhisparr: true),
            SceneSearchOutcome.Unconfirmed
                => new SceneActionResult(SceneRefusalKind.None, SearchIsWithWhisparr: false),
            SceneSearchOutcome.NoEntry
                => ActionRefused(SceneRefusalKind.WhisparrHasNoEntryForScene),
            SceneSearchOutcome.DidNotReach => ActionRefused(SceneRefusalKind.DidNotReachWhisparr),
            SceneSearchOutcome.Declined => ActionRefused(SceneRefusalKind.InstanceRefused),
            _ => throw new UnreachableException(),
        };
    }
}
