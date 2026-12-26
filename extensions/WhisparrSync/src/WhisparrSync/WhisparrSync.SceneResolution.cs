using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Missing;
using WhisparrSync.Refusals;
using WhisparrSync.Scene;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private sealed record SceneVerbTarget(MonitoringTarget Target, string RemoteId);

    private sealed record SceneGround(SceneVerbTarget Resolved, SceneOnInstance Row);

    private sealed record SceneExclusionGround(SceneVerbTarget Resolved, SceneExclusionLookup Held);

    private static SceneDetailView NothingWasSent(SceneRefusalKind refusal)
        => new(refusal, WhisparrEntityState.StatusUnknown, null, null, null, false, null, false);

    private static SceneActionResult ActionRefused(SceneRefusalKind refusal) => new(refusal, false);

    private static SceneActionResult ActionRefused(Refusal refusal)
        => new(SceneRefusalFor(refusal.Kind), false, refusal.GoneQualityProfile, refusal.LibraryPath);

    // A null answer is a request that produced none. What the instance then holds is read by the
    // browser's own re-read rather than claimed here.
    private static SceneActionResult Classified(WhisparrResponse? answered)
        => new(
            SceneRefusalFor(answered?.Outcome() ?? MonitorRefusalKind.DidNotReachWhisparr),
            SearchIsWithWhisparr: false);

    private static SceneRefusalKind SceneRefusalFor(MonitorRefusalKind refusal)
        => refusal switch
        {
            MonitorRefusalKind.None => SceneRefusalKind.None,
            MonitorRefusalKind.NoQualityProfile
                => SceneRefusalKind.InstanceOffersNoQualityProfile,
            MonitorRefusalKind.NoRootFolder => SceneRefusalKind.InstanceOffersNoRootFolder,
            MonitorRefusalKind.NoAgreedRootForThisEntity
                => SceneRefusalKind.NoAgreedRootForThisEntity,
            MonitorRefusalKind.NoRootFolderInThisLibraryPath
                => SceneRefusalKind.NoRootFolderInThisLibraryPath,
            MonitorRefusalKind.ChosenQualityProfileGone => SceneRefusalKind.ChosenQualityProfileGone,
            MonitorRefusalKind.DidNotReachWhisparr => SceneRefusalKind.DidNotReachWhisparr,
            MonitorRefusalKind.InstanceRefused => SceneRefusalKind.InstanceRefused,
            MonitorRefusalKind.AnswerTooLargeToRead => SceneRefusalKind.AnswerTooLargeToRead,
            _ => throw new ArgumentOutOfRangeException(
                nameof(refusal), refusal, "This refusal has no scene refusal written down for it."),
        };

    // The identity is resolved server-side off the library's own stored row, so no scene identifier
    // a browser supplied reaches a request. It is bounded here, the last point before one could.
    private static async Task<(SceneVerbTarget? Resolved, SceneRefusalKind Refusal)>
        ResolveSceneVerbTargetAsync(
            int coveId,
            MonitoringTarget? known,
            WhisparrAccess whisparr,
            LibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        if ((known
                ?? await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false))
            is not { } target)
        {
            return (null, SceneRefusalKind.NoInstanceConnected);
        }

        if (target.Source is not { } source)
        {
            return (null, SceneRefusalKind.DidNotReachWhisparr);
        }

        var identity = await sceneCards.ResolveOneAsync(coveId, source, ct)
            .ConfigureAwait(false);
        if (identity.RemoteId is not { } remoteId)
        {
            return (null, identity.Refusal);
        }

        if (!IsBoundedSceneId(remoteId))
        {
            return (null, SceneRefusalKind.NoIdentityInThisNamespace);
        }

        return (new SceneVerbTarget(target, remoteId), SceneRefusalKind.None);
    }

    // A row the read established nothing about is held apart from an absence: the first claims
    // nothing about the instance, the second is the instance reporting that it holds no entry.
    private static async Task<(SceneOnInstance? Row, SceneRefusalKind Refusal)> ReadSceneRowAsync(
        SceneVerbTarget resolved,
        ILogger log,
        CancellationToken ct)
    {
        var answered = await ContainedAsync(
            () => resolved.Target.Instance.ReadSceneByRemoteIdAsync(
                resolved.RemoteId, ct),
            resolved.Target,
            log,
            ct).ConfigureAwait(false);
        if (answered is null)
        {
            return (null, SceneRefusalKind.DidNotReachWhisparr);
        }

        var row = SceneRowProjector.ReadRow(answered);
        return row.State == MissingSceneState.StatusUnknown
            ? (null, SceneRefusalKind.DidNotReachWhisparr)
            : (row, SceneRefusalKind.None);
    }

    private enum SceneSearchOutcome
    {
        Confirmed,

        // The instance took the command, and the read of it did not confirm it.
        Unconfirmed,
        DidNotReach,
        Declined,
        NoEntry,
    }

    // The row decides whether the command is sent at all: a scene the instance holds no entry for
    // has no instance-side identifier for the command to name. The scene tab and a catalogue card
    // both search through here, so the two cannot come to answer one row differently.
    private static async Task<SceneSearchOutcome> SearchRowAsync(
        SceneOnInstance row, MonitoringTarget target, ILogger log, CancellationToken ct)
    {
        if (row.State == MissingSceneState.NotAdded)
        {
            return SceneSearchOutcome.NoEntry;
        }

        return row.InstanceId is { } sceneId
            ? await SearchScenesConfirmedAsync(target, [sceneId], log, ct).ConfigureAwait(false)
            : SceneSearchOutcome.Declined;
    }

    // The command is read back by its id, so a success status alone is never the evidence. One read
    // and no loop: nothing here says a release was taken. A body naming no command that can be read
    // is the instance declining, not an accepted search: nothing was named that could be asked about
    // afterwards. A success whose body is past the read limit is an accepted search instead, because
    // the limit is this product's own.
    private static async Task<SceneSearchOutcome> SearchScenesConfirmedAsync(
        MonitoringTarget target, IReadOnlyList<int> sceneIds, ILogger log, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            return await SendSearchAsync(target, sceneIds, log, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException stopped) when (ct.IsCancellationRequested)
        {
            throw new SearchCancelledException(stopped);
        }
    }

    private static async Task<SceneSearchOutcome> SendSearchAsync(
        MonitoringTarget target, IReadOnlyList<int> sceneIds, ILogger log, CancellationToken ct)
    {
        var posted = await ContainedAsync(
            () => target.Instance.SearchScenesAsync(sceneIds, ct), target, log, ct).ConfigureAwait(false);
        if (posted is null)
        {
            return SceneSearchOutcome.DidNotReach;
        }

        if (posted.Refusal is MonitorRefusalKind.AnswerTooLargeToRead
            && WhisparrResponse.OutcomeOf(posted.StatusCode) is MonitorRefusalKind.None)
        {
            return SceneSearchOutcome.Unconfirmed;
        }

        if (posted.Outcome() is not MonitorRefusalKind.None
            || CommandProjector.IdIn(posted) is not { } commandId)
        {
            return SceneSearchOutcome.Declined;
        }

        var readBack = await ContainedAsync(
            () => target.Instance.ReadCommandAsync(commandId, ct), target, log, ct).ConfigureAwait(false);
        return readBack is not null && CommandProjector.Confirmed(readBack, commandId)
            ? SceneSearchOutcome.Confirmed
            : SceneSearchOutcome.Unconfirmed;
    }

    // The read decides whether the verb is sent at all: a scene the instance holds no entry for
    // has no instance-side identifier for the field-scoped patch to name.
    private static async Task<SceneActionResult> SetSceneMonitoringResolvedAsync(
        bool monitored,
        int coveId,
        MonitoringTarget? known,
        SceneExclusionReading? selection,
        WhisparrAccess whisparr,
        LibraryCardIdentityPort sceneCards,
        CancellationToken ct)
    {
        var log = whisparr.Log;

        var (ground, refusal) = await GroundSceneVerbAsync(
            coveId, known, whisparr, sceneCards, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return ActionRefused(refusal);
        }

        // Only the monitoring direction is refused: an unmonitor stops the instance wanting the
        // scene, which the exclusion asks for too.
        if (monitored
            && await ExclusionRefusalAsync(ground.Resolved, selection, log, ct).ConfigureAwait(false)
                is var excluded and not SceneRefusalKind.None)
        {
            return ActionRefused(excluded);
        }

        if (ground.Row.State == MissingSceneState.NotAdded)
        {
            return ActionRefused(SceneRefusalKind.WhisparrHasNoEntryForScene);
        }

        if (ground.Row.State == (monitored ? MissingSceneState.Monitored : MissingSceneState.Unmonitored))
        {
            return ActionRefused(SceneRefusalKind.SceneIsAlreadyInThatState);
        }

        return await SetHeldSceneMonitoredAsync(
            ground.Row.InstanceId, monitored, ground.Resolved.Target, log, ct).ConfigureAwait(false);
    }

    private static async Task<SceneActionResult> SetHeldSceneMonitoredAsync(
        int? instanceId, bool monitored, MonitoringTarget target, ILogger log, CancellationToken ct)
    {
        if (instanceId is not { } sceneId)
        {
            return ActionRefused(SceneRefusalKind.InstanceRefused);
        }

        return Classified(await ContainedAsync(
            () => target.Instance.SetSceneMonitoredAsync(sceneId, monitored, ct),
            target,
            log,
            ct).ConfigureAwait(false));
    }

    // The order the whole surface shares: the instance, then the identity, then the instance's
    // own row.
    private static async Task<(SceneGround? Ground, SceneRefusalKind Refusal)>
        GroundSceneVerbAsync(
            int coveId,
            MonitoringTarget? known,
            WhisparrAccess whisparr,
            LibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        var log = whisparr.Log;

        var (resolved, refusal) = await ResolveSceneVerbTargetAsync(
            coveId, known, whisparr, sceneCards, ct).ConfigureAwait(false);
        if (resolved is null)
        {
            return (null, refusal);
        }

        var (row, readRefusal) = await ReadSceneRowAsync(resolved, log, ct)
            .ConfigureAwait(false);
        return row is null
            ? (null, readRefusal)
            : (new SceneGround(resolved, row), SceneRefusalKind.None);
    }

    // No scene read happens here. An exclusion governs what a later catalogue addition takes, and
    // whether the instance holds the scene now does not bear on that.
    private static async Task<(SceneExclusionGround? Ground, SceneRefusalKind Refusal)>
        GroundExclusionVerbAsync(
            int coveId,
            MonitoringTarget? known,
            WhisparrAccess whisparr,
            LibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        var log = whisparr.Log;

        var (resolved, refusal) = await ResolveSceneVerbTargetAsync(
            coveId, known, whisparr, sceneCards, ct).ConfigureAwait(false);
        if (resolved is null)
        {
            return (null, refusal);
        }

        var held = await FindExclusionAsync(resolved, log, ct).ConfigureAwait(false);
        return held.ReadCompleted
            ? (new SceneExclusionGround(resolved, held), SceneRefusalKind.None)
            : (null, SceneRefusalKind.DidNotReachWhisparr);
    }

    private static Task<SceneExclusionLookup> FindExclusionAsync(
        SceneVerbTarget resolved,
        ILogger log,
        CancellationToken ct)
        => ContainedAsync(
            () => resolved.Target.Instance.FindSceneExclusionAsync(resolved.RemoteId, ct),
            resolved.Target,
            SceneExclusionLookup.DidNotComplete,
            log,
            ct);

    // An add, a monitor and a search are refused on an excluded scene, because the instance would
    // take each of them. A selection passes the list it read once for the whole run; a single
    // scene reads the list for itself. A list that did not arrive whole refuses the verb, since it
    // cannot say the scene is not excluded.
    private static async Task<SceneRefusalKind> ExclusionRefusalAsync(
        SceneVerbTarget resolved,
        SceneExclusionReading? selection,
        ILogger log,
        CancellationToken ct)
    {
        bool readCompleted;
        bool excluded;
        if (selection is not null)
        {
            readCompleted = selection.ReadCompleted;
            excluded = selection.Excluded.Contains(resolved.RemoteId);
        }
        else
        {
            var held = await FindExclusionAsync(resolved, log, ct).ConfigureAwait(false);
            readCompleted = held.ReadCompleted;
            excluded = held.ExclusionId is not null;
        }

        if (!readCompleted)
        {
            return SceneRefusalKind.DidNotReachWhisparr;
        }

        return excluded ? SceneRefusalKind.SceneIsExcluded : SceneRefusalKind.None;
    }

    // One exclusion read for a whole selection rather than one per scene in it. The identifiers
    // stay in this process: the list is read whole and reduced here.
    private static async Task<SceneExclusionReading> ReadSelectionExclusionsAsync(
        IReadOnlyList<int> coveIds,
        MonitoringTarget target,
        LibraryCardIdentityPort sceneCards,
        ILogger log,
        CancellationToken ct)
    {
        if (target.Source is not { } source)
        {
            return SceneExclusionReading.DidNotComplete;
        }

        var identities = await sceneCards.ResolveAsync(coveIds, source, ct).ConfigureAwait(false);

        return await ContainedAsync(
            () => target.Instance.ReduceExclusionsAsync(
                [.. identities.Select(identity => identity.RemoteId)], ct),
            target,
            SceneExclusionReading.DidNotComplete,
            log,
            ct).ConfigureAwait(false);
    }

    // Null where the instance gave no whole answer. An identifier with no key is a scene it does not
    // hold.
    private static Task<IReadOnlyDictionary<string, WhisparrHeldCard>?> ReadHeldScenesAsync(
        IReadOnlyList<string> remoteIds, MonitoringTarget target, ILogger log, CancellationToken ct)
        => ContainedAsync<IReadOnlyDictionary<string, WhisparrHeldCard>?>(
            async () => await target.Instance.ReadHeldSceneCardsAsync(remoteIds, ct)
                .ConfigureAwait(false),
            target,
            null,
            log,
            ct);

    private static async Task<IReadOnlyDictionary<string, WhisparrHeldCard>?> ReadSelectionHeldAsync(
        IReadOnlyList<int> coveIds,
        MonitoringTarget target,
        LibraryCardIdentityPort sceneCards,
        ILogger log,
        CancellationToken ct)
    {
        if (target.Source is not { } source)
        {
            return null;
        }

        var identities = await sceneCards.ResolveAsync(coveIds, source, ct).ConfigureAwait(false);

        return await ReadHeldScenesAsync(
            [.. identities.Select(identity => identity.RemoteId).Distinct()], target, log, ct)
            .ConfigureAwait(false);
    }
}
