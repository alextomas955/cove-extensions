using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Composes the scene add with the acquisition-suppressing flag set, so the instance is asked
    // to look for nothing.
    internal static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        AddSceneAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            ILibraryCardIdentityPort sceneCards,
            IServiceScopeFactory scopes,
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

        return TypedResults.Ok(
            await AddSceneResolvedAsync(
                coveId, known: null, selection: null, whisparr, sceneCards, scopes, ct)
                .ConfigureAwait(false));
    }

    // Reached by the route once it has checked the tier, and by a batch run that carries no
    // principal of its own. With known and selection supplied neither the instance nor the
    // exclusion list is read again, so a selection costs one read of each rather than one per scene.
    private static async Task<SceneActionResult> AddSceneResolvedAsync(
        int coveId,
        MonitoringTarget? known,
        SceneExclusionReading? selection,
        WhisparrAccess whisparr,
        ILibraryCardIdentityPort sceneCards,
        IServiceScopeFactory scopes,
        CancellationToken ct)
    {
        var log = whisparr.Log;

        var (ground, refusal) = await GroundSceneVerbAsync(
            coveId, known, whisparr, sceneCards, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return ActionRefused(refusal);
        }

        if (await ExclusionRefusalAsync(ground.Resolved, selection, log, ct).ConfigureAwait(false)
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
        // The root is counted over this scene's own files rather than its studio's, and as System: a
        // per-principal filter would report a video that holds a file as holding none, and the add
        // would go to the wrong root with no error.
        var defaults = await ReadAddDefaultsAsync(
            target, log, EntityRootThrough(scopes, target, FilesOfVideo(coveId)), ct)
            .ConfigureAwait(false);
        if (defaults is null)
        {
            return ActionRefused(SceneRefusalKind.DidNotReachWhisparr);
        }

        if (defaults.Defaults is not { } composeWith)
        {
            return ActionRefused(SceneRefusalFor(defaults.Refusal));
        }

        var added = await ContainedAsync(
            () => AddPastDateGateAsync(
                target.Instance, ground.Resolved.RemoteId, monitored: false, composeWith, ct),
            target,
            log,
            ct).ConfigureAwait(false);

        return Classified(added);
    }

    // Sets the monitored flag and nothing else. The instance is asked to look for nothing now.
    internal static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        MonitorSceneAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            ILibraryCardIdentityPort sceneCards,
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

        return TypedResults.Ok(
            await SetSceneMonitoringResolvedAsync(
                monitored: true, coveId, known: null, selection: null, whisparr, sceneCards, ct)
                .ConfigureAwait(false));
    }

    // Governs what the instance takes from here on and retracts nothing already downloaded.
    internal static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        UnmonitorSceneAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            ILibraryCardIdentityPort sceneCards,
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

        return TypedResults.Ok(
            await SetSceneMonitoringResolvedAsync(
                monitored: false, coveId, known: null, selection: null, whisparr, sceneCards, ct)
                .ConfigureAwait(false));
    }

    // Whisparr downloads a monitored scene even while it is on the exclusion list, so the scene is
    // unmonitored as well. One a person already excluded and Whisparr does not monitor is in the state
    // asked for, so nothing is sent. The entry a date gate made does not keep the scene from being
    // added, so it is turned into the person's own. Retracts nothing already downloaded.
    internal static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        ExcludeSceneAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            ILibraryCardIdentityPort sceneCards,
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

        return TypedResults.Ok(
            await ExcludeSceneResolvedAsync(
                coveId, known: null, selection: null, whisparr, sceneCards, ct)
                .ConfigureAwait(false));
    }

    // With selection supplied, what the instance holds is not read again, so a selection costs one
    // read of it rather than one per scene.
    private static async Task<SceneActionResult> ExcludeSceneResolvedAsync(
        int coveId,
        MonitoringTarget? known,
        IReadOnlyDictionary<string, WhisparrHeldCard>? selection,
        WhisparrAccess whisparr,
        ILibraryCardIdentityPort sceneCards,
        CancellationToken ct)
    {
        var log = whisparr.Log;

        var (ground, refusal) = await GroundExclusionVerbAsync(
            coveId, known, whisparr, sceneCards, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return ActionRefused(refusal);
        }

        var target = ground.Resolved.Target;
        var remoteId = ground.Resolved.RemoteId;
        if ((selection ?? await ReadHeldScenesAsync([remoteId], target, log, ct).ConfigureAwait(false))
            is not { } held)
        {
            return ActionRefused(SceneRefusalKind.DidNotReachWhisparr);
        }

        var excludedByAPerson = ground.Held is { ExclusionId: not null, ByDateGate: false };

        // Unmonitored first: a failure after it leaves a scene that downloads nothing by itself and
        // still offers Exclude, where an excluded scene offers no way to unmonitor it.
        if (held.TryGetValue(remoteId, out var card) && card.Monitored is not false)
        {
            var unmonitored = await SetHeldSceneMonitoredAsync(
                card.InstanceId, monitored: false, target, log, ct).ConfigureAwait(false);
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

        var excluded = await ContainedAsync(
            () => ground.Held.ExclusionId is { } exclusionId
                ? target.Instance.TakeOverSceneExclusionAsync(exclusionId, remoteId, title, ct)
                : target.Instance.AddSceneExclusionAsync(remoteId, title, ct),
            target,
            log,
            ct).ConfigureAwait(false);

        return Classified(excluded);
    }

    // The exclusion is addressed by the exclusion row's own identifier, so the list is read first.
    // A list naming no exclusion for the scene leaves it in the state asked for, so nothing is sent.
    internal static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        RemoveSceneExclusionAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            ILibraryCardIdentityPort sceneCards,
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

        return TypedResults.Ok(
            await RemoveSceneExclusionResolvedAsync(
                coveId, known: null, whisparr, sceneCards, ct)
                .ConfigureAwait(false));
    }

    private static async Task<SceneActionResult> RemoveSceneExclusionResolvedAsync(
        int coveId,
        MonitoringTarget? known,
        WhisparrAccess whisparr,
        ILibraryCardIdentityPort sceneCards,
        CancellationToken ct)
    {
        var log = whisparr.Log;

        var (ground, refusal) = await GroundExclusionVerbAsync(
            coveId, known, whisparr, sceneCards, ct)
            .ConfigureAwait(false);
        if (ground is null)
        {
            return ActionRefused(refusal);
        }

        if (ground.Held.ExclusionId is not { } exclusionId)
        {
            return ActionRefused(SceneRefusalKind.SceneIsNotExcluded);
        }

        var removed = await ContainedAsync(
            () => ground.Resolved.Target.Instance.RemoveSceneExclusionAsync(
                exclusionId,
                ct),
            ground.Resolved.Target,
            log,
            ct).ConfigureAwait(false);

        return Classified(removed);
    }

    // The one verb on this surface that can make an instance download.
    // The answer claims only that the instance holds the command, read back by the command's own
    // identifier. Nothing here waits for a download, reads a queue, or says a release was taken.
    internal static async Task<Results<Ok<SceneActionResult>, BadRequest, ForbiddenProblem>>
        SearchSceneNowAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            ILibraryCardIdentityPort sceneCards,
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

        return TypedResults.Ok(
            await SearchSceneResolvedAsync(
                coveId, known: null, selection: null, monitoredOnly: false, whisparr, sceneCards, ct)
                .ConfigureAwait(false));
    }

    // monitoredOnly is a selection's scope rather than the instance's: a selection searches only the
    // scenes the instance monitors, so its cost outside Cove stays bounded by what the reader
    // already asked the instance to want. One scene is searched whatever its flag, as the instance
    // runs a search posted through its API either way.
    private static async Task<SceneActionResult> SearchSceneResolvedAsync(
        int coveId,
        MonitoringTarget? known,
        SceneExclusionReading? selection,
        bool monitoredOnly,
        WhisparrAccess whisparr,
        ILibraryCardIdentityPort sceneCards,
        CancellationToken ct)
    {
        var log = whisparr.Log;

        var (ground, refusal) = await GroundSceneVerbAsync(
            coveId, known, whisparr, sceneCards, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return ActionRefused(refusal);
        }

        if (await ExclusionRefusalAsync(ground.Resolved, selection, log, ct).ConfigureAwait(false)
            is var excluded and not SceneRefusalKind.None)
        {
            return ActionRefused(excluded);
        }

        if (monitoredOnly && ground.Row.State == MissingSceneState.Unmonitored)
        {
            return ActionRefused(SceneRefusalKind.WhisparrIsNotMonitoringThisScene);
        }

        return await SearchRowAsync(
                ground.Row,
                ground.Resolved.Target,
                log,
                ct,
                unansweredReadBack: SceneSearchOutcome.Unconfirmed).ConfigureAwait(false) switch
        {
            SceneSearchOutcome.Confirmed
                => new SceneActionResult(SceneRefusalKind.None, SearchIsWithWhisparr: true),
            SceneSearchOutcome.Unconfirmed
                => new SceneActionResult(SceneRefusalKind.None, SearchIsWithWhisparr: false),
            SceneSearchOutcome.NoEntry
                => ActionRefused(SceneRefusalKind.WhisparrHasNoEntryForScene),
            SceneSearchOutcome.DidNotReach => ActionRefused(SceneRefusalKind.DidNotReachWhisparr),
            _ => ActionRefused(SceneRefusalKind.InstanceRefused),
        };
    }
}
