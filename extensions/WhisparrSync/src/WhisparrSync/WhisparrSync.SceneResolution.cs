using System.Diagnostics;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Refusals;
using WhisparrSync.Scene;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private sealed record SceneVerbTarget(WhisparrTarget Target, string RemoteId);

    private sealed record SceneGround(SceneVerbTarget Resolved, SceneOnInstance Row);

    private sealed record SceneExclusionGround(SceneVerbTarget Resolved, SceneExclusionLookup Held);

    private static SceneDetailView NothingWasSent(SceneRefusalKind refusal)
        => new(refusal, WhisparrEntityState.StatusUnknown, null, null, null, false, null, false);

    private static SceneActionResult ActionRefused(SceneRefusalKind refusal) => new(refusal, false);

    private static SceneActionResult ActionRefused(Refusal refusal)
        => new(SceneRefusalFor(refusal.Kind), false, refusal.GoneQualityProfile, refusal.LibraryPath);

    // What the instance then holds is read by the browser's own re-read rather than claimed here.
    private static SceneActionResult Classified(WhisparrAnswer answered)
        => ActionRefused(SceneRefusalFor(Refusal.OfWrite(answered)));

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
            MonitorRefusalKind.NotConfigured
                or MonitorRefusalKind.CallerMayNotReachThisEntity
                or MonitorRefusalKind.NoIdentityInThisNamespace
                or MonitorRefusalKind.SeveralIdentitiesInThisNamespace
                or MonitorRefusalKind.MetadataSourceNotRead
                or MonitorRefusalKind.InstanceHoldsNoSuchEntity
                or MonitorRefusalKind.InstanceDidNotReportTheChange
                => throw new ArgumentException($"{refusal} is about a studio or performer.", nameof(refusal)),
            _ => throw new UnreachableException(),
        };

    // The identity is resolved server-side off the library's own stored row, so no scene identifier
    // a browser supplied reaches a request. It is bounded here, the last point before one could.
    private static async Task<(SceneVerbTarget? Resolved, SceneRefusalKind Refusal)>
        ResolveSceneAsync(
            int coveId,
            WhisparrTarget? connected,
            LibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        if (connected is not { } target)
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

        if (!RouteInput.IsBoundedSceneId(remoteId))
        {
            return (null, SceneRefusalKind.NoIdentityInThisNamespace);
        }

        return (new SceneVerbTarget(target, remoteId), SceneRefusalKind.None);
    }

    // Null where the read established nothing, which is not the instance reporting that it holds no
    // entry.
    private static async Task<SceneOnInstance?> ReadSceneRowAsync(SceneVerbTarget resolved, CancellationToken ct)
        => resolved.Target.Counted(
            await resolved.Target.Instance.ReadSceneByRemoteIdAsync(resolved.RemoteId, ct)
                .ConfigureAwait(false)).Value;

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
        SceneOnInstance row, WhisparrTarget target, CancellationToken ct)
    {
        if (row.State == MissingSceneState.NotAdded)
        {
            return SceneSearchOutcome.NoEntry;
        }

        return row.InstanceId is { } sceneId
            ? await SearchScenesConfirmedAsync(target, [sceneId], ct).ConfigureAwait(false)
            : SceneSearchOutcome.Declined;
    }

    // The command is read back by its id, so a success status alone is never the evidence. One read
    // and no loop: nothing here says a release was taken. A body naming no command that can be read
    // is the instance declining, not an accepted search: nothing was named that could be asked about
    // afterwards. A success whose body is past the read limit is an accepted search instead, because
    // the limit is this product's own.
    private static async Task<SceneSearchOutcome> SearchScenesConfirmedAsync(
        WhisparrTarget target, IReadOnlyList<int> sceneIds, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            return await SendSearchAsync(target, sceneIds, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException stopped) when (ct.IsCancellationRequested)
        {
            throw new SearchCancelledException(stopped);
        }
    }

    private static async Task<SceneSearchOutcome> SendSearchAsync(
        WhisparrTarget target, IReadOnlyList<int> sceneIds, CancellationToken ct)
    {
        var posted = target.Counted(
            await target.Instance.SearchScenesAsync(sceneIds, ct).ConfigureAwait(false));
        if (posted.Value is { } commandId)
        {
            var readBack = target.Counted(
                await target.Instance.ReadCommandAsync(commandId, ct).ConfigureAwait(false));
            return readBack.Value == commandId ? SceneSearchOutcome.Confirmed : SceneSearchOutcome.Unconfirmed;
        }

        return posted switch
        {
            { Outcome: WhisparrOutcome.NoAnswer } => SceneSearchOutcome.DidNotReach,
            { Outcome: WhisparrOutcome.TooLarge, Taken: true } => SceneSearchOutcome.Unconfirmed,
            _ => SceneSearchOutcome.Declined,
        };
    }

    // The read decides whether the verb is sent at all: a scene the instance holds no entry for
    // has no instance-side identifier for the field-scoped patch to name.
    private static async Task<SceneActionResult> SetSceneMonitoringResolvedAsync(
        bool monitored,
        int coveId,
        WhisparrTarget? connected,
        WhisparrAnswer<IReadOnlySet<string>>? selection,
        LibraryCardIdentityPort sceneCards,
        CancellationToken ct)
    {
        var (ground, refusal) = await GroundSceneVerbAsync(
            coveId, connected, sceneCards, ct).ConfigureAwait(false);
        if (ground is null)
        {
            return ActionRefused(refusal);
        }

        // Only the monitoring direction is refused: an unmonitor stops the instance wanting the
        // scene, which the exclusion asks for too.
        if (monitored
            && await ExclusionRefusalAsync(ground.Resolved, selection, ct).ConfigureAwait(false)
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
            ground.Row.InstanceId, monitored, ground.Resolved.Target, ct).ConfigureAwait(false);
    }

    private static async Task<SceneActionResult> SetHeldSceneMonitoredAsync(
        int? instanceId, bool monitored, WhisparrTarget target, CancellationToken ct)
    {
        if (instanceId is not { } sceneId)
        {
            return ActionRefused(SceneRefusalKind.InstanceRefused);
        }

        return Classified(target.Counted(
            await target.Instance.SetSceneMonitoredAsync(sceneId, monitored, ct).ConfigureAwait(false)));
    }

    // The order the whole surface shares: the instance, then the identity, then the instance's
    // own row.
    private static async Task<(SceneGround? Ground, SceneRefusalKind Refusal)>
        GroundSceneVerbAsync(
            int coveId,
            WhisparrTarget? connected,
            LibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        var (resolved, refusal) = await ResolveSceneAsync(
            coveId, connected, sceneCards, ct).ConfigureAwait(false);
        if (resolved is null)
        {
            return (null, refusal);
        }

        return await ReadSceneRowAsync(resolved, ct).ConfigureAwait(false) is { } row
            ? (new SceneGround(resolved, row), SceneRefusalKind.None)
            : (null, SceneRefusalKind.DidNotReachWhisparr);
    }

    // No scene read happens here. An exclusion governs what a later catalogue addition takes, and
    // whether the instance holds the scene now does not bear on that.
    private static async Task<(SceneExclusionGround? Ground, SceneRefusalKind Refusal)>
        GroundExclusionVerbAsync(
            int coveId,
            WhisparrTarget? connected,
            LibraryCardIdentityPort sceneCards,
            CancellationToken ct)
    {
        var (resolved, refusal) = await ResolveSceneAsync(
            coveId, connected, sceneCards, ct).ConfigureAwait(false);
        if (resolved is null)
        {
            return (null, refusal);
        }

        return (await FindExclusionAsync(resolved, ct).ConfigureAwait(false)).Value is { } held
            ? (new SceneExclusionGround(resolved, held), SceneRefusalKind.None)
            : (null, SceneRefusalKind.DidNotReachWhisparr);
    }

    private static async Task<WhisparrAnswer<SceneExclusionLookup>> FindExclusionAsync(
        SceneVerbTarget resolved, CancellationToken ct)
        => resolved.Target.Counted(
            await resolved.Target.Instance.FindSceneExclusionAsync(resolved.RemoteId, ct).ConfigureAwait(false));

    // An add, a monitor and a search are refused on an excluded scene, because the instance would
    // take each of them. A selection passes the list it read once for the whole run; a single
    // scene reads the list for itself. A list that did not arrive whole refuses the verb, since it
    // cannot say the scene is not excluded.
    private static async Task<SceneRefusalKind> ExclusionRefusalAsync(
        SceneVerbTarget resolved,
        WhisparrAnswer<IReadOnlySet<string>>? selection,
        CancellationToken ct)
    {
        var excluded = selection is null
            ? IsNamed((await FindExclusionAsync(resolved, ct).ConfigureAwait(false)).Value)
            : selection.Value?.Contains(resolved.RemoteId);

        return excluded switch
        {
            null => SceneRefusalKind.DidNotReachWhisparr,
            true => SceneRefusalKind.SceneIsExcluded,
            false => SceneRefusalKind.None,
        };

        static bool? IsNamed(SceneExclusionLookup? listed) => listed is null ? null : listed.ExclusionId is not null;
    }

    // One exclusion read for a whole selection rather than one per scene in it. The identifiers
    // stay in this process: the list is read whole and reduced here.
    private static async Task<WhisparrAnswer<IReadOnlySet<string>>> ReadSelectionExclusionsAsync(
        IReadOnlyList<int> coveIds,
        WhisparrTarget target,
        LibraryCardIdentityPort sceneCards,
        CancellationToken ct)
    {
        if (target.Source is not { } source)
        {
            return new WhisparrAnswer<IReadOnlySet<string>>(WhisparrOutcome.NoAnswer, null, null);
        }

        var identities = await sceneCards.ResolveAsync(coveIds, source, ct).ConfigureAwait(false);

        return await target.Instance
            .ReduceExclusionsAsync([.. identities.Select(identity => identity.RemoteId)], ct)
            .ConfigureAwait(false);
    }

    // Null where the instance did not say what it holds. An identifier with no key is a scene it does not
    // hold.
    private static async Task<IReadOnlyDictionary<string, WhisparrHeldCard>?> ReadHeldScenesAsync(
        IReadOnlyList<string> remoteIds, WhisparrTarget target, CancellationToken ct)
        => target.CountedWhereRead(
            await target.Instance.ReadHeldSceneCardsAsync(remoteIds, ct).ConfigureAwait(false)).Value;

    private static async Task<IReadOnlyDictionary<string, WhisparrHeldCard>?> ReadSelectionHeldAsync(
        IReadOnlyList<int> coveIds,
        WhisparrTarget target,
        LibraryCardIdentityPort sceneCards,
        CancellationToken ct)
    {
        if (target.Source is not { } source)
        {
            return null;
        }

        var identities = await sceneCards.ResolveAsync(coveIds, source, ct).ConfigureAwait(false);

        return await ReadHeldScenesAsync(
            [.. identities.Select(identity => identity.RemoteId).Distinct()], target, ct)
            .ConfigureAwait(false);
    }
}
