using WhisparrSync.Adding;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Syncing;

internal static class OwnedSceneOffer
{
    // Where the lookup did not answer, the add's own refusal still tells a held scene from a
    // declined one.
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
    private static async Task<SceneOnInstance?> HeldSceneAsync(
        WhisparrTarget target, string identity, CancellationToken ct)
        => (await target.Instance.ReadHeldSceneCardsAsync([identity], ct).ConfigureAwait(false)).Value is { } cards
            ? HeldRowIn(cards, identity)
            : null;

    // No add follows here, so a lookup that did not answer is counted toward the stop.
    private static async Task<SyncRegistration> HeldOrNotAddedAsync(
        WhisparrTarget target, string identity, CancellationToken ct)
    {
        var read = target.CountedWhereRead(
            await target.Instance.ReadHeldSceneCardsAsync([identity], ct).ConfigureAwait(false));
        if (read.Value is not { } cards)
        {
            return SyncRegistration.UnansweredBy(read);
        }

        return HeldRowIn(cards, identity) is { } held
            ? SyncRegistration.HeldAs(held)
            : SyncRegistration.NotAdded;
    }

    private static SceneOnInstance? HeldRowIn(
        IReadOnlyDictionary<string, WhisparrHeldCard> cards, string identity)
        => cards.TryGetValue(identity, out var card)
            ? new SceneOnInstance(card.State, card.InstanceId, card.Path, HasFile: card.HasFile, FileName: card.FileName)
            : null;

    // Not for a scene that this run added. The flag is set by Whisparr's own numeric scene id. It
    // comes from the lookup's row, or from one read of a scene whose add was refused as already held
    // or named no entry.
    //
    // Whisparr downloads a monitored scene even while it is on the exclusion list. A held scene is
    // sent no add, so the list is read here for it.
    internal static async Task<WrittenScene> MonitorAsync(
        WhisparrTarget target,
        string identity,
        SyncRegistration offered,
        CancellationToken ct)
    {
        if (offered.Held is { State: not WhisparrEntityState.Monitored })
        {
            var listed = await new SceneRegistrar(target)
                .ReadExclusionBeforeActingAsync(identity, ct).ConfigureAwait(false);
            if (listed.Value is not { } exclusion)
            {
                return SceneRegistration.Unanswered;
            }

            if (exclusion.ByAPerson)
            {
                return SceneRegistration.Excluded;
            }
        }

        var sceneId = offered.InstanceId ?? target.Counted(
            await target.Instance.ReadSceneByRemoteIdAsync(identity, ct).ConfigureAwait(false)).Value?.InstanceId;

        // With no id there is no flag to set, and the scene counts as not monitored.
        return sceneId is { } named
            ? await SceneWrites.SendAsync(
                target,
                new SceneWrite(named, identity, SceneSetting.Monitored(true))
                {
                    FollowsImport = offered.FileAttached,
                    NeedsAFileIn = offered.AttachedFrom,
                },
                ct).ConfigureAwait(false)
            : SceneRegistration.Unanswered;
    }
}
