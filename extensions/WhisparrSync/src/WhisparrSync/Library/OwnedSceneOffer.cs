using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Monitoring;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Library;

/// <summary>Offers one scene of the library to Whisparr, and monitors it where that was asked.</summary>
internal static class OwnedSceneOffer
{
    // A scene the instance holds is found by a lookup and sent no add. Where that lookup did not
    // answer, the add's own refusal still tells a held scene from a declined one.
    internal static async Task<SyncRegistration> OfferAsync(
        WhisparrTarget target,
        AddDefaults runWide,
        string identity,
        EntityPlacement? placement,
        CancellationToken ct)
    {
        target.Unanswered.ThrowIfStopped();
        if (placement is null)
        {
            return await HeldOrNotAddedAsync(target, identity, ct).ConfigureAwait(false);
        }

        if (await HeldSceneAsync(target, identity, ct).ConfigureAwait(false) is { } held)
        {
            return SyncRegistration.HeldAs(held);
        }

        return await new SceneRegistrar(target).AddOwnedAsync(
                identity,
                runWide with { RootFolderPath = placement.RootFolderPath ?? runWide.RootFolderPath },
                placement.EntityFolderPath,
                ct)
            .ConfigureAwait(false);
    }

    // Asked before the add: Whisparr checks an add's folder before it refuses a scene it already
    // holds, and that check takes longer the more scenes it holds. A lookup that did not answer is
    // not counted toward the stop, because the add that follows it is.
    //
    // The row answers the scene's id and folder too, so a held scene is read once.
    private static async Task<SceneOnInstance?> HeldSceneAsync(
        WhisparrTarget target, string identity, CancellationToken ct)
        => (await target.Instance.ReadHeldSceneCardsAsync([identity], ct).ConfigureAwait(false)).Value is { } cards
            ? HeldRowIn(cards, identity)
            : null;

    // For a scene no root folder can take. No add follows, so a lookup that did not answer is counted
    // toward the stop here.
    private static async Task<SyncRegistration> HeldOrNotAddedAsync(
        WhisparrTarget target, string identity, CancellationToken ct)
    {
        var read = target.CountedWhereRead(
            await target.Instance.ReadHeldSceneCardsAsync([identity], ct).ConfigureAwait(false));
        if (read.Value is not { } cards)
        {
            return SyncRegistration.Unanswered;
        }

        return HeldRowIn(cards, identity) is { } held
            ? SyncRegistration.HeldAs(held)
            : SyncRegistration.NotAdded;
    }

    private static SceneOnInstance? HeldRowIn(
        IReadOnlyDictionary<string, WhisparrHeldCard> cards, string identity)
        => cards.TryGetValue(identity, out var card)
            ? new SceneOnInstance(
                card.Monitored switch
                {
                    true => MissingSceneState.Monitored,
                    false => MissingSceneState.Unmonitored,
                    null => MissingSceneState.StatusUnknown,
                },
                card.InstanceId,
                card.Path,
                HasFile: card.HasFile)
            : null;

    // Null unless the reader asked, so monitoring costs only where it was asked for. One request at
    // a time: the instance's command queue is the shared resource.
    internal static Func<string, SyncRegistration, CancellationToken, Task<SceneMonitorTally>>? MonitorFor(
        bool alsoMonitor, WhisparrTarget target)
        => alsoMonitor
            ? (identity, offered, ct) => MonitorOfferedSceneAsync(target, identity, offered, ct)
            : null;

    // The flag is set by the instance's own numeric scene id, which this product does not hold:
    // taken off an accepted add's answer or the lookup's row, or off one read of a scene whose add
    // was refused as already held.
    //
    // Whisparr downloads a monitored scene even while it is on the exclusion list. A held scene is
    // sent no add, so the list is read here for it. A scene that is monitored already gains nothing
    // from the write, so it is not asked about.
    private static async Task<SceneMonitorTally> MonitorOfferedSceneAsync(
        WhisparrTarget target,
        string identity,
        SyncRegistration offered,
        CancellationToken ct)
    {
        if (offered.Held is { State: not MissingSceneState.Monitored })
        {
            var listed = await new SceneRegistrar(target)
                .ReadExclusionBeforeActingAsync(identity, ct).ConfigureAwait(false);
            if (listed.Value is not { } exclusion)
            {
                return SceneMonitorTally.NotMonitored;
            }

            if (exclusion.ByAPerson)
            {
                return SceneMonitorTally.Excluded;
            }
        }

        var sceneId = offered.InstanceId ?? target.Counted(
            await target.Instance.ReadSceneByRemoteIdAsync(identity, ct).ConfigureAwait(false)).Value?.InstanceId;

        // No id is no flag to set. Answering nothing counts it as not monitored, which is the
        // reading that claims less rather than more.
        return sceneId is { } named
            ? SceneMonitorTally.For(target.Counted(
                await target.Instance.SetSceneMonitoredAsync(named, monitored: true, ct).ConfigureAwait(false)))
            : SceneMonitorTally.NotMonitored;
    }
}
