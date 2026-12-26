using System.Diagnostics;
using Cove.Plugins;
using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

/// <summary>The actions on one scene of the library.</summary>
/// <remarks>A click and a selection both come through here, so the two cannot behave differently.</remarks>
internal sealed class SceneActions(
    SceneReader scenes, LibraryCardIdentityPort sceneCards, IExtensionServiceScopeFactory scopes)
{
    // Reached by the route once it has checked the tier, and by a batch run that carries no
    // principal of its own. With selection supplied the exclusion list is not read again, so a
    // selection costs one read of it rather than one per scene.
    internal async Task<SceneActionResult> AddAsync(
        int coveId,
        WhisparrTarget? connected,
        WhisparrAnswer<IReadOnlySet<string>>? selection,
        CancellationToken ct)
    {
        var (ground, refusal) = await scenes.GroundAsync(
            coveId, connected, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return SceneAnswers.Refused(refusal);
        }

        if (await ground.Resolved.ExclusionRefusalAsync(selection, ct).ConfigureAwait(false)
            is var excluded and not SceneRefusalKind.None)
        {
            return SceneAnswers.Refused(excluded);
        }

        if (ground.Row.State != MissingSceneState.NotAdded)
        {
            return SceneAnswers.Refused(SceneRefusalKind.WhisparrAlreadyHoldsThisScene);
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
            return SceneAnswers.Refused(defaults.Refusal);
        }

        return SceneAnswers.Classified(await new SceneRegistrar(target)
            .AddAsync(ground.Resolved.RemoteId, monitored: false, composeWith, folder: null, ct)
            .ConfigureAwait(false));
    }

    // The read decides whether the verb is sent at all: a scene the instance holds no entry for
    // has no instance-side identifier for the field-scoped patch to name.
    internal async Task<SceneActionResult> SetMonitoringAsync(
        bool monitored,
        int coveId,
        WhisparrTarget? connected,
        WhisparrAnswer<IReadOnlySet<string>>? selection,
        CancellationToken ct)
    {
        var (ground, refusal) = await scenes.GroundAsync(
            coveId, connected, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return SceneAnswers.Refused(refusal);
        }

        // Only the monitoring direction is refused: an unmonitor stops the instance wanting the
        // scene, which the exclusion asks for too.
        if (monitored
            && await ground.Resolved.ExclusionRefusalAsync(selection, ct).ConfigureAwait(false)
                is var excluded and not SceneRefusalKind.None)
        {
            return SceneAnswers.Refused(excluded);
        }

        if (ground.Row.State == MissingSceneState.NotAdded)
        {
            return SceneAnswers.Refused(SceneRefusalKind.WhisparrHasNoEntryForScene);
        }

        if (ground.Row.State == (monitored ? MissingSceneState.Monitored : MissingSceneState.Unmonitored))
        {
            return SceneAnswers.Refused(SceneRefusalKind.SceneIsAlreadyInThatState);
        }

        return await SetHeldMonitoredAsync(
            ground.Row.InstanceId, monitored, ground.Resolved.Target, ct).ConfigureAwait(false);
    }

    private static async Task<SceneActionResult> SetHeldMonitoredAsync(
        int? instanceId, bool monitored, WhisparrTarget target, CancellationToken ct)
    {
        if (instanceId is not { } sceneId)
        {
            return SceneAnswers.Refused(SceneRefusalKind.InstanceRefused);
        }

        return SceneAnswers.Classified(target.Counted(
            await target.Instance.SetSceneMonitoredAsync(sceneId, monitored, ct).ConfigureAwait(false)));
    }

    // With selection supplied, what the instance holds is not read again, so a selection costs one
    // read of it rather than one per scene.
    internal async Task<SceneActionResult> ExcludeAsync(
        int coveId,
        WhisparrTarget? connected,
        IReadOnlyDictionary<string, WhisparrHeldCard>? selection,
        CancellationToken ct)
    {
        var (ground, refusal) = await scenes.GroundExclusionAsync(
            coveId, connected, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return SceneAnswers.Refused(refusal);
        }

        var target = ground.Resolved.Target;
        var remoteId = ground.Resolved.RemoteId;
        if ((selection ?? await SceneReader.ReadHeldAsync([remoteId], target, ct).ConfigureAwait(false))
            is not { } held)
        {
            return SceneAnswers.Refused(SceneRefusalKind.DidNotReachWhisparr);
        }

        var excludedByAPerson = ground.Held.ByAPerson;

        // Unmonitored first: a failure after it leaves a scene that downloads nothing by itself and
        // still offers Exclude, where an excluded scene offers no way to unmonitor it.
        if (held.TryGetValue(remoteId, out var card) && card.Monitored is not false)
        {
            var unmonitored = await SetHeldMonitoredAsync(
                card.InstanceId, monitored: false, target, ct).ConfigureAwait(false);
            if (excludedByAPerson || unmonitored.Refusal is not SceneRefusalKind.None)
            {
                return unmonitored;
            }
        }
        else if (excludedByAPerson)
        {
            return SceneAnswers.Refused(SceneRefusalKind.SceneIsAlreadyExcluded);
        }

        var title = await sceneCards.TitleOfAsync(coveId, ct).ConfigureAwait(false);

        var excluded = target.Counted(
            await (ground.Held.ExclusionId is { } exclusionId
                ? target.Instance.TakeOverSceneExclusionAsync(exclusionId, remoteId, title, ct)
                : target.Instance.AddSceneExclusionAsync(remoteId, title, ct)).ConfigureAwait(false));

        return SceneAnswers.Classified(excluded);
    }

    internal async Task<SceneActionResult> RemoveExclusionAsync(
        int coveId,
        WhisparrTarget? connected,
        CancellationToken ct)
    {
        var (ground, refusal) = await scenes.GroundExclusionAsync(
            coveId, connected, ct)
            .ConfigureAwait(false);
        if (ground is null)
        {
            return SceneAnswers.Refused(refusal);
        }

        if (ground.Held.ExclusionId is not { } exclusionId)
        {
            return SceneAnswers.Refused(SceneRefusalKind.SceneIsNotExcluded);
        }

        var removed = ground.Resolved.Target.Counted(
            await ground.Resolved.Target.Instance.RemoveSceneExclusionAsync(exclusionId, ct)
                .ConfigureAwait(false));

        return SceneAnswers.Classified(removed);
    }

    // monitoredOnly is a selection's scope rather than the instance's: a selection searches only the
    // scenes the instance monitors, so its cost outside Cove stays bounded by what the reader
    // already asked the instance to want. One scene is searched whatever its flag, as the instance
    // runs a search posted through its API either way.
    internal async Task<SceneActionResult> SearchAsync(
        int coveId,
        WhisparrTarget? connected,
        WhisparrAnswer<IReadOnlySet<string>>? selection,
        bool monitoredOnly,
        CancellationToken ct)
    {
        var (ground, refusal) = await scenes.GroundAsync(
            coveId, connected, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return SceneAnswers.Refused(refusal);
        }

        if (await ground.Resolved.ExclusionRefusalAsync(selection, ct).ConfigureAwait(false)
            is var excluded and not SceneRefusalKind.None)
        {
            return SceneAnswers.Refused(excluded);
        }

        if (monitoredOnly && ground.Row.State == MissingSceneState.Unmonitored)
        {
            return SceneAnswers.Refused(SceneRefusalKind.WhisparrIsNotMonitoringThisScene);
        }

        return await SceneSearch.SearchRowAsync(ground.Row, ground.Resolved.Target, ct)
                .ConfigureAwait(false) switch
        {
            SceneSearchOutcome.Confirmed
                => new SceneActionResult(SceneRefusalKind.None, SearchIsWithWhisparr: true),
            SceneSearchOutcome.Unconfirmed
                => new SceneActionResult(SceneRefusalKind.None, SearchIsWithWhisparr: false),
            SceneSearchOutcome.NoEntry
                => SceneAnswers.Refused(SceneRefusalKind.WhisparrHasNoEntryForScene),
            SceneSearchOutcome.DidNotReach => SceneAnswers.Refused(SceneRefusalKind.DidNotReachWhisparr),
            SceneSearchOutcome.Declined => SceneAnswers.Refused(SceneRefusalKind.InstanceRefused),
            _ => throw new UnreachableException(),
        };
    }
}
