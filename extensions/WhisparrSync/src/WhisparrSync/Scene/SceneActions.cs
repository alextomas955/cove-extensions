using System.Diagnostics;
using Cove.Plugins;
using WhisparrSync.Adding;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

/// <summary>What a selection reads once for all its scenes, by what its verb asks about.</summary>
internal sealed record SceneSelectionReading(
    WhisparrAnswer<IReadOnlySet<string>>? Exclusions = null,
    IReadOnlyDictionary<string, WhisparrHeldCard>? Held = null);

/// <summary>The actions on one scene of the library.</summary>
/// <remarks>A click and a selection both come through here, so the two cannot behave differently.</remarks>
internal sealed class SceneActions(
    SceneReader scenes, LibraryCardIdentityPort sceneCards, IExtensionServiceScopeFactory scopes)
{
    /// <summary>Carries out one verb on one scene.</summary>
    /// <remarks>
    /// The caller answers for who may do it: a route checks the tier, and a run carries no principal of
    /// its own. <paramref name="selection"/> is null for a click, which reads what it needs for its
    /// one scene.
    /// </remarks>
    // A selection searches only the scenes the instance monitors, so its cost outside Cove stays
    // bounded by what the reader already asked the instance to want. One scene is searched whatever
    // its flag, as the instance runs a search posted through its API either way.
    internal Task<SceneActionResult> ActAsync(
        SceneBatchVerb verb,
        int coveId,
        WhisparrTarget? connected,
        SceneSelectionReading? selection,
        CancellationToken ct)
        => verb switch
        {
            SceneBatchVerb.Add => AddAsync(coveId, connected, selection?.Exclusions, ct),
            SceneBatchVerb.Monitor
                => SetMonitoringAsync(monitored: true, coveId, connected, selection?.Exclusions, ct),
            SceneBatchVerb.Unmonitor
                => SetMonitoringAsync(monitored: false, coveId, connected, selection: null, ct),
            SceneBatchVerb.Search => SearchAsync(
                coveId, connected, selection?.Exclusions, monitoredOnly: selection is not null, ct),
            SceneBatchVerb.Exclude => ExcludeAsync(coveId, connected, selection?.Held, ct),
            SceneBatchVerb.RemoveExclusion => RemoveExclusionAsync(coveId, connected, ct),
            _ => throw new UnreachableException(),
        };

    // Composes the scene add with the acquisition-suppressing flag set, so the instance is asked to
    // look for nothing.
    private async Task<SceneActionResult> AddAsync(
        int coveId,
        WhisparrTarget? connected,
        WhisparrAnswer<IReadOnlySet<string>>? selection,
        CancellationToken ct)
    {
        var (ground, refusal) = await scenes.GroundAsync(
            coveId, connected, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return Refused(refusal);
        }

        if (await ground.Resolved.ExclusionRefusalAsync(selection, ct).ConfigureAwait(false)
            is var excluded and not RefusalKind.None)
        {
            return Refused(excluded);
        }

        if (ground.Row.State != WhisparrEntityState.NotAdded)
        {
            return Refused(RefusalKind.WhisparrAlreadyHoldsThisScene);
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
            return Refused(defaults.Refusal);
        }

        return Classified(await new SceneRegistrar(target)
            .AddAsync(ground.Resolved.RemoteId, monitored: false, composeWith, folder: null, ct)
            .ConfigureAwait(false));
    }

    // Sets the monitored flag and nothing else: the instance is asked to look for nothing now, and
    // nothing already downloaded is retracted. The read decides whether the verb is sent at all: a
    // scene the instance holds no entry for has no instance-side identifier for the field-scoped patch
    // to name.
    private async Task<SceneActionResult> SetMonitoringAsync(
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
            return Refused(refusal);
        }

        // Only the monitoring direction is refused: an unmonitor stops the instance wanting the
        // scene, which the exclusion asks for too.
        if (monitored
            && await ground.Resolved.ExclusionRefusalAsync(selection, ct).ConfigureAwait(false)
                is var excluded and not RefusalKind.None)
        {
            return Refused(excluded);
        }

        if (ground.Row.State == WhisparrEntityState.NotAdded)
        {
            return Refused(RefusalKind.WhisparrHasNoEntryForScene);
        }

        if (ground.Row.State == (monitored ? WhisparrEntityState.Monitored : WhisparrEntityState.Unmonitored))
        {
            return Refused(RefusalKind.SceneIsAlreadyInThatState);
        }

        return await SetHeldMonitoredAsync(
            ground.Row.InstanceId, monitored, ground.Resolved.Target, ct).ConfigureAwait(false);
    }

    private static async Task<SceneActionResult> SetHeldMonitoredAsync(
        int? instanceId, bool monitored, WhisparrTarget target, CancellationToken ct)
    {
        if (instanceId is not { } sceneId)
        {
            return Refused(RefusalKind.InstanceRefused);
        }

        return Classified(target.Counted(
            await target.Instance.SetSceneMonitoredAsync(sceneId, monitored, ct).ConfigureAwait(false)));
    }

    // Whisparr downloads a monitored scene even while it is on the exclusion list, so the scene is
    // unmonitored as well. One a person already excluded and Whisparr does not monitor is in the state
    // asked for, so nothing is sent. The entry a date gate made does not keep the scene from being
    // added, so it is turned into the person's own. Retracts nothing already downloaded.
    private async Task<SceneActionResult> ExcludeAsync(
        int coveId,
        WhisparrTarget? connected,
        IReadOnlyDictionary<string, WhisparrHeldCard>? selection,
        CancellationToken ct)
    {
        var (ground, refusal) = await scenes.GroundExclusionAsync(
            coveId, connected, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return Refused(refusal);
        }

        var target = ground.Resolved.Target;
        var remoteId = ground.Resolved.RemoteId;
        if ((selection ?? await SceneReader.ReadHeldAsync([remoteId], target, ct).ConfigureAwait(false))
            is not { } held)
        {
            return Refused(RefusalKind.DidNotReachWhisparr);
        }

        var excludedByAPerson = ground.Held.ByAPerson;

        // Unmonitored first: a failure after it leaves a scene that downloads nothing by itself and
        // still offers Exclude, where an excluded scene offers no way to unmonitor it.
        if (held.TryGetValue(remoteId, out var card) && card.Monitored is not false)
        {
            var unmonitored = await SetHeldMonitoredAsync(
                card.InstanceId, monitored: false, target, ct).ConfigureAwait(false);
            if (excludedByAPerson || unmonitored.Refusal.Kind is not RefusalKind.None)
            {
                return unmonitored;
            }
        }
        else if (excludedByAPerson)
        {
            return Refused(RefusalKind.SceneIsAlreadyExcluded);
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
    private async Task<SceneActionResult> RemoveExclusionAsync(
        int coveId,
        WhisparrTarget? connected,
        CancellationToken ct)
    {
        var (ground, refusal) = await scenes.GroundExclusionAsync(
            coveId, connected, ct)
            .ConfigureAwait(false);
        if (ground is null)
        {
            return Refused(refusal);
        }

        if (ground.Held.ExclusionId is not { } exclusionId)
        {
            return Refused(RefusalKind.SceneIsNotExcluded);
        }

        var removed = ground.Resolved.Target.Counted(
            await ground.Resolved.Target.Instance.RemoveSceneExclusionAsync(exclusionId, ct)
                .ConfigureAwait(false));

        return Classified(removed);
    }

    // The one verb here that can make an instance download. The answer claims only that the instance
    // holds the command, read back by the command's own identifier. Nothing here waits for a download,
    // reads a queue, or says a release was taken.
    private async Task<SceneActionResult> SearchAsync(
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
            return Refused(refusal);
        }

        if (await ground.Resolved.ExclusionRefusalAsync(selection, ct).ConfigureAwait(false)
            is var excluded and not RefusalKind.None)
        {
            return Refused(excluded);
        }

        if (monitoredOnly && ground.Row.State == WhisparrEntityState.Unmonitored)
        {
            return Refused(RefusalKind.WhisparrIsNotMonitoringThisScene);
        }

        return await SceneSearch.SearchRowAsync(ground.Row, ground.Resolved.Target, ct)
                .ConfigureAwait(false) switch
        {
            SceneSearchOutcome.Confirmed
                => new SceneActionResult(RefusalKind.None, SearchIsWithWhisparr: true),
            SceneSearchOutcome.Unconfirmed
                => new SceneActionResult(RefusalKind.None, SearchIsWithWhisparr: false),
            SceneSearchOutcome.NoEntry
                => Refused(RefusalKind.WhisparrHasNoEntryForScene),
            SceneSearchOutcome.DidNotReach => Refused(RefusalKind.DidNotReachWhisparr),
            SceneSearchOutcome.Declined => Refused(RefusalKind.InstanceRefused),
            _ => throw new UnreachableException(),
        };
    }

    private static SceneActionResult Refused(Refusal refusal) => new(refusal, SearchIsWithWhisparr: false);

    // What the instance then holds is read by the browser's own re-read rather than claimed here.
    private static SceneActionResult Classified(WhisparrAnswer answered)
        => Refused(Refusal.OfWrite(answered));
}
