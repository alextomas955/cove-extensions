using System.Diagnostics;
using Cove.Plugins;
using WhisparrSync.Adding;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

internal sealed record SceneSelectionReading(
    WhisparrAnswer<IReadOnlySet<string>>? Exclusions = null,
    IReadOnlyDictionary<string, WhisparrHeldCard>? Held = null);

/// <summary>
/// The actions on one scene of the library. A click and a selection both come through here, so the
/// two cannot behave differently.
/// </summary>
internal sealed class SceneActions(
    SceneReader scenes, EntityNamePort names, IExtensionServiceScopeFactory scopes)
{
    /// <summary>Carries out one verb on one scene. The caller answers for who may do it.</summary>
    /// <param name="selection">Null for a click, which reads what it needs for its one
    /// scene.</param>
    // A selection searches only the scenes Whisparr monitors, so its cost outside Cove stays
    // bounded by what the user already wants. One scene is searched whatever its flag.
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

        // The root is counted over this scene's own files, not its studio's.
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

    // Whisparr starts no search for this, and nothing already downloaded is taken back. A scene
    // Whisparr holds no entry for has no id to set the flag on.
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

        // Only monitoring is refused. An unmonitor stops Whisparr wanting the scene, which the
        // exclusion asks for too.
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

    /// <summary>Whisparr judges the next release it finds for the scene by the profile.</summary>
    internal async Task<Refusal> ChangeQualityProfileAsync(
        int coveId, int qualityProfileId, WhisparrTarget? connected, CancellationToken ct)
    {
        var (ground, refusal) = await scenes.GroundAsync(coveId, connected, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return refusal;
        }

        if (ground.Row.InstanceId is not { } sceneId)
        {
            return RefusalKind.WhisparrHasNoEntryForScene;
        }

        var target = ground.Resolved.Target;
        if (await QualityProfileOffered.RefusalOfAsync(qualityProfileId, target, ct).ConfigureAwait(false)
            is var notOffered and not RefusalKind.None)
        {
            return notOffered;
        }

        return Refusal.OfWrite(target.Counted(
            await target.Instance.SetSceneQualityProfileAsync(sceneId, qualityProfileId, ct)
                .ConfigureAwait(false)));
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
    // unmonitored as well. An entry that a date gate made does not keep the scene from being added,
    // so it is turned into the user's own.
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

        var title = await names.ReadSceneTitleAsync(coveId, ct).ConfigureAwait(false);

        var excluded = target.Counted(
            await (ground.Held.ExclusionId is { } exclusionId
                ? target.Instance.TakeOverSceneExclusionAsync(exclusionId, remoteId, title, ct)
                : target.Instance.AddSceneExclusionAsync(remoteId, title, ct)).ConfigureAwait(false));

        return Classified(excluded);
    }

    // The exclusion is addressed by its row's own identifier, so the list is read first.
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

    // The one action here that can make Whisparr download. The answer claims only that Whisparr
    // holds the command, not that a release was found.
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

    private static SceneActionResult Classified(WhisparrAnswer answered)
        => Refused(Refusal.OfWrite(answered));
}
