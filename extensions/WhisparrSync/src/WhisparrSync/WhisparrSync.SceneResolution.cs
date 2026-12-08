using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Scene;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private sealed record SceneVerbTarget(MonitoringTarget Target, string RemoteId);

    private sealed record SceneGround(SceneVerbTarget Resolved, SceneOnInstance Row);

    private sealed record SceneExclusionGround(SceneVerbTarget Resolved, SceneExclusionLookup Held);

    private static SceneDetailView NothingWasSent(SceneRefusalKind refusal)
        => new(refusal, false, null, null, null, null, null, false, null);

    private static SceneActionResult ActionRefused(SceneRefusalKind refusal) => new(refusal, false);

    private static SceneActionResult Took() => new(SceneRefusalKind.None, false);

    // A null answer is a request that produced none. What the instance then holds is read by the
    // browser's own re-read rather than claimed here.
    private static SceneActionResult Classified(WhisparrResponse? answered)
    {
        if (answered is null)
        {
            return ActionRefused(SceneRefusalKind.DidNotReachWhisparr);
        }

        return MonitoringProjector.Accepted(answered) is MonitorRefusalKind.None
            ? Took()
            : ActionRefused(SceneRefusalKind.InstanceRefused);
    }

    private static SceneRefusalKind SceneRefusalFor(MonitorRefusalKind refusal)
        => refusal switch
        {
            MonitorRefusalKind.NoQualityProfile
                => SceneRefusalKind.InstanceOffersNoQualityProfile,
            MonitorRefusalKind.NoRootFolder => SceneRefusalKind.InstanceOffersNoRootFolder,
            MonitorRefusalKind.NoAgreedRootForThisEntity
                => SceneRefusalKind.NoAgreedRootForThisEntity,
            _ => SceneRefusalKind.InstanceRefused,
        };

    // The identity is resolved server-side off the library's own stored row, so no scene identifier
    // a browser supplied reaches a request. It is bounded here, the last point before one could.
    private static async Task<(SceneVerbTarget? Resolved, SceneRefusalKind Refusal)>
        ResolveSceneVerbTargetAsync(
            int coveId,
            MonitoringTarget? known,
            WhisparrAccess whisparr,
            ILibraryCardIdentityPort sceneCards,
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
        DidNotReach,
        Declined,
    }

    // The command is read back by its id, so a success status alone is never the evidence. One read
    // and no loop: nothing here says a release was taken. A body naming no command that can be read
    // is the instance declining, not an accepted search: nothing was named that could be asked about
    // afterwards.
    private static async Task<SceneSearchOutcome> SearchSceneConfirmedAsync(
        MonitoringTarget target, int sceneId, ILogger log, CancellationToken ct)
    {
        var posted = await ContainedAsync(
            () => target.Instance.SearchSceneAsync(sceneId, ct), target, log, ct).ConfigureAwait(false);
        if (posted is null)
        {
            return SceneSearchOutcome.DidNotReach;
        }

        if (MonitoringProjector.Accepted(posted) is not MonitorRefusalKind.None
            || CommandProjector.IdIn(posted) is not { } commandId)
        {
            return SceneSearchOutcome.Declined;
        }

        var readBack = await ContainedAsync(
            () => target.Instance.ReadCommandAsync(commandId, ct), target, log, ct).ConfigureAwait(false);
        if (readBack is null)
        {
            return SceneSearchOutcome.DidNotReach;
        }

        return CommandProjector.Confirmed(readBack, commandId)
            ? SceneSearchOutcome.Confirmed
            : SceneSearchOutcome.Declined;
    }

    // The read decides whether the verb is sent at all: a scene the instance holds no entry for
    // has no instance-side identifier for the field-scoped patch to name.
    private static async Task<SceneActionResult> SetSceneMonitoringResolvedAsync(
        bool monitored,
        int coveId,
        MonitoringTarget? known,
        SceneExclusionReading? selection,
        WhisparrAccess whisparr,
        ILibraryCardIdentityPort sceneCards,
        CancellationToken ct)
    {
        var (_, _, _, log) = whisparr;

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

        if (ground.Row.InstanceId is not { } sceneId)
        {
            return ActionRefused(SceneRefusalKind.InstanceRefused);
        }

        var target = ground.Resolved.Target;
        var flipped = await ContainedAsync(
            () => ground.Resolved.Target.Instance.SetSceneMonitoredAsync(
                sceneId, monitored, ct),
            target,
            log,
            ct).ConfigureAwait(false);

        return Classified(flipped);
    }

    // The order the whole surface shares: the instance, then the identity, then the instance's
    // own row.
    private static async Task<(SceneGround? Ground, SceneRefusalKind Refusal)>
        GroundSceneVerbAsync(
            int coveId,
            MonitoringTarget? known,
            WhisparrAccess whisparr,
            ILibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        var (_, _, _, log) = whisparr;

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
            ILibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        var (_, _, _, log) = whisparr;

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
        => ContainedExclusionReadAsync(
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
        ILibraryCardIdentityPort sceneCards,
        ILogger log,
        CancellationToken ct)
    {
        if (target.Source is not { } source)
        {
            return SceneExclusionReading.DidNotComplete;
        }

        var identities = await sceneCards.ResolveAsync(coveIds, source, ct).ConfigureAwait(false);

        return await ContainedExclusionReadAsync(
            () => target.Instance.ReduceExclusionsAsync(
                [.. identities.Select(identity => identity.RemoteId)], ct),
            target,
            SceneExclusionReading.DidNotComplete,
            log,
            ct).ConfigureAwait(false);
    }

    // Contained the way every other request off this surface is: a read that raised produced no
    // whole answer, which is not the same as a list naming no exclusion.
    private static async Task<T> ContainedExclusionReadAsync<T>(
        Func<Task<T>> read,
        MonitoringTarget target,
        T dropped,
        ILogger log,
        CancellationToken ct)
    {
        try
        {
            return await read().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception failure)
            when (failure is HttpRequestException or IOException or TaskCanceledException)
        {
            WhisparrSyncLog.MonitoringRequestContained(
                log,
                WhisparrSyncLog.Classify(failure),
                target.Binding.BaseAddress.Host);
            return dropped;
        }
    }
}
