using System.Diagnostics;
using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Extensions.Shared;
using Cove.Plugins;
using WhisparrSync.Adding;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

internal sealed record SceneSelectionReading(
    WhisparrAnswer<IReadOnlySet<string>>? Exclusions = null,
    IReadOnlyDictionary<string, WhisparrHeldCard>? Held = null,
    OfferedQualityProfiles? Profiles = null);

/// <summary>
/// The actions on one scene of the library. A click and a selection both come through here, so the
/// two cannot behave differently.
/// </summary>
internal sealed class SceneActions(
    SceneReader scenes,
    EntityNamePort names,
    IExtensionServiceScopeFactory scopes,
    IAuthorizationService authorization)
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
                => SetMonitoringAsync(
                    monitored: true, coveId, connected, selection?.Exclusions, isClick: selection is null, ct),
            SceneBatchVerb.Unmonitor
                => SetMonitoringAsync(
                    monitored: false, coveId, connected, selection: null, isClick: selection is null, ct),
            SceneBatchVerb.Search => SearchAsync(
                coveId, connected, selection?.Exclusions, monitoredOnly: selection is not null, ct),
            SceneBatchVerb.SearchBetterFiles => SearchBetterFileAsync(coveId, connected, selection, ct),
            SceneBatchVerb.Exclude => ExcludeAsync(coveId, connected, ct),
            SceneBatchVerb.RemoveExclusion => RemoveExclusionAsync(coveId, connected, selection?.Held, ct),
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
        bool isClick,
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
            ground.Resolved.KeepAs(ground.Row.InstanceId, monitored, ground.BegunBefore);
            return Refused(RefusalKind.SceneIsAlreadyInThatState);
        }

        return Refused(await ground.Resolved
            .SetMonitoredAsync(ground.Row.InstanceId, monitored, followsImport: isClick, ct)
            .ConfigureAwait(false));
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

        return await SceneWrites.PressAsync(
                target,
                // An import that a sync or a link job asked for can be running.
                new SceneWrite(sceneId, ground.Resolved.RemoteId, SceneSetting.QualityProfile(qualityProfileId))
                {
                    FollowsImport = true,
                },
                ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Unmonitors the scene and removes its running downloads. The caller answers for the permission to do
    /// so, and this for whether <paramref name="caller"/> may see the video, because it deletes data.
    /// </summary>
    internal async Task<DownloadRemovalResult> RemoveDownloadsAsync(
        int coveId, WhisparrTarget? connected, CovePrincipal? caller, CancellationToken ct)
    {
        var allowed = await EntityAuthorization.AllowedOnlyAsync(
                authorization, caller, EntityKinds.Video, Permissions.VideosRead, [coveId], ct)
            .ConfigureAwait(false);
        if (allowed.Count == 0)
        {
            return SceneDownloadRemoval.NothingChanged(RefusalKind.CallerMayNotReachThisEntity);
        }

        var (resolved, refusal) = await scenes.ResolveAsync(coveId, connected, ct).ConfigureAwait(false);
        return resolved is null
            ? SceneDownloadRemoval.NothingChanged(refusal)
            : await SceneDownloadRemoval.RunAsync(resolved, reached: null, ct).ConfigureAwait(false);
    }

    private async Task<SceneActionResult> ExcludeAsync(
        int coveId, WhisparrTarget? connected, CancellationToken ct)
    {
        var (resolved, refusal) = await scenes.ResolveAsync(coveId, connected, ct).ConfigureAwait(false);
        if (resolved is null)
        {
            return Refused(refusal);
        }

        var title = await names.ReadSceneTitleAsync(coveId, ct).ConfigureAwait(false);
        return Refused(await resolved.ExcludeAsync(title, ct).ConfigureAwait(false));
    }

    private async Task<SceneActionResult> RemoveExclusionAsync(
        int coveId,
        WhisparrTarget? connected,
        IReadOnlyDictionary<string, WhisparrHeldCard>? selection,
        CancellationToken ct)
    {
        var (resolved, refusal) = await scenes.ResolveAsync(coveId, connected, ct).ConfigureAwait(false);
        if (resolved is null)
        {
            return Refused(refusal);
        }

        var removed = Refused(await resolved.RemoveExclusionAsync(ct).ConfigureAwait(false));
        return removed with
        {
            StillMonitored = removed.Refusal.Kind is RefusalKind.None
                && selection?.GetValueOrDefault(resolved.RemoteId) is { Monitored: true },
        };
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

        return await SearchedAsync(ground, ct).ConfigureAwait(false);
    }

    // Whisparr takes this search for a scene that it does not monitor, and leaves it unmonitored.
    private async Task<SceneActionResult> SearchBetterFileAsync(
        int coveId, WhisparrTarget? connected, SceneSelectionReading? selection, CancellationToken ct)
    {
        var (ground, refusal) = await scenes.GroundAsync(coveId, connected, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return Refused(refusal);
        }

        if (await ground.Resolved.ExclusionRefusalAsync(selection?.Exclusions, ct).ConfigureAwait(false)
            is var excluded and not RefusalKind.None)
        {
            return Refused(excluded);
        }

        return NoBetterFileFor(ground.Row, selection?.Profiles) is var refused and not RefusalKind.None
            ? Refused(refused)
            : await SearchedAsync(ground, ct).ConfigureAwait(false);
    }

    // The profile comes before the quality of the file: with upgrades off, Whisparr compares the file
    // with the lowest quality that the profile allows. What Whisparr did not say is no reason to search.
    private static RefusalKind NoBetterFileFor(SceneOnInstance row, OfferedQualityProfiles? profiles)
    {
        if (row.State == WhisparrEntityState.NotAdded)
        {
            return RefusalKind.WhisparrHasNoEntryForScene;
        }

        if (row.HasFile is not true)
        {
            return row.HasFile is false ? RefusalKind.WhisparrHasNoFileForScene : RefusalKind.DidNotReachWhisparr;
        }

        var profile = profiles?.Offered.FirstOrDefault(offered => offered.Id == row.QualityProfileId);
        return (profile?.UpgradesAllowed, row.QualityCutoffNotMet) switch
        {
            (false, _) => RefusalKind.QualityProfileAllowsNoUpgrades,
            (true, false) => RefusalKind.FileIsAtTheWantedQuality,
            (true, true) => RefusalKind.None,
            _ => RefusalKind.DidNotReachWhisparr,
        };
    }

    private static async Task<SceneActionResult> SearchedAsync(SceneGround ground, CancellationToken ct)
        => await SceneSearch.SearchRowAsync(ground.Row, ground.Resolved.Target, ct).ConfigureAwait(false) switch
        {
            SceneSearchOutcome.Confirmed
                => new SceneActionResult(RefusalKind.None, SearchIsWithWhisparr: true),
            SceneSearchOutcome.Unconfirmed
                => new SceneActionResult(RefusalKind.None, SearchIsWithWhisparr: false),
            SceneSearchOutcome.NoEntry
                => Refused(RefusalKind.WhisparrHasNoEntryForScene),
            SceneSearchOutcome.DidNotReach => Refused(RefusalKind.DidNotReachWhisparr),
            SceneSearchOutcome.Declined => Refused(RefusalKind.InstanceRefused),
            SceneSearchOutcome.DownloadsPaused => Refused(RefusalKind.DownloadsPaused),
            _ => throw new UnreachableException(),
        };

    private static SceneActionResult Refused(Refusal refusal) => new(refusal, SearchIsWithWhisparr: false);

    private static SceneActionResult Classified(WhisparrAnswer answered)
        => Refused(Refusal.OfWrite(answered));
}
