using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

/// <summary>A scene and Whisparr's own row for it.</summary>
internal sealed record SceneGround(SceneVerbTarget Resolved, SceneOnInstance Row);

/// <summary>A scene and what Whisparr's exclusion list says of it.</summary>
internal sealed record SceneExclusionGround(SceneVerbTarget Resolved, SceneExclusionLookup Held);

/// <summary>Reads what Whisparr holds of the scenes of this library.</summary>
internal sealed class SceneReader(LibraryCardIdentityPort sceneCards)
{
    // The identity is resolved server-side off the library's own stored row, so no scene identifier
    // a browser supplied reaches a request. It is bounded here, the last point before one could.
    internal async Task<(SceneVerbTarget? Resolved, SceneRefusalKind Refusal)>
        ResolveAsync(
            int coveId,
            WhisparrTarget? connected,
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

    // The order the whole surface shares: the instance, then the identity, then the instance's
    // own row.
    internal async Task<(SceneGround? Ground, SceneRefusalKind Refusal)>
        GroundAsync(
            int coveId,
            WhisparrTarget? connected,
            CancellationToken ct)
    {
        var (resolved, refusal) = await ResolveAsync(
            coveId, connected, ct).ConfigureAwait(false);
        if (resolved is null)
        {
            return (null, refusal);
        }

        return await resolved.ReadRowAsync(ct).ConfigureAwait(false) is { } row
            ? (new SceneGround(resolved, row), SceneRefusalKind.None)
            : (null, SceneRefusalKind.DidNotReachWhisparr);
    }

    // No scene read happens here. An exclusion governs what a later catalogue addition takes, and
    // whether the instance holds the scene now does not bear on that.
    internal async Task<(SceneExclusionGround? Ground, SceneRefusalKind Refusal)>
        GroundExclusionAsync(
            int coveId,
            WhisparrTarget? connected,
            CancellationToken ct)
    {
        var (resolved, refusal) = await ResolveAsync(
            coveId, connected, ct).ConfigureAwait(false);
        if (resolved is null)
        {
            return (null, refusal);
        }

        return (await resolved.FindExclusionAsync(ct).ConfigureAwait(false)).Value is { } held
            ? (new SceneExclusionGround(resolved, held), SceneRefusalKind.None)
            : (null, SceneRefusalKind.DidNotReachWhisparr);
    }

    // One exclusion read for a whole selection rather than one per scene in it. The identifiers
    // stay in this process: the list is read whole and reduced here.
    internal async Task<WhisparrAnswer<IReadOnlySet<string>>> ReadSelectionExclusionsAsync(
        IReadOnlyList<int> coveIds,
        WhisparrTarget target,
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
    internal static async Task<IReadOnlyDictionary<string, WhisparrHeldCard>?> ReadHeldAsync(
        IReadOnlyList<string> remoteIds, WhisparrTarget target, CancellationToken ct)
        => target.CountedWhereRead(
            await target.Instance.ReadHeldSceneCardsAsync(remoteIds, ct).ConfigureAwait(false)).Value;

    internal async Task<IReadOnlyDictionary<string, WhisparrHeldCard>?> ReadSelectionHeldAsync(
        IReadOnlyList<int> coveIds,
        WhisparrTarget target,
        CancellationToken ct)
    {
        if (target.Source is not { } source)
        {
            return null;
        }

        var identities = await sceneCards.ResolveAsync(coveIds, source, ct).ConfigureAwait(false);

        return await ReadHeldAsync(
            [.. identities.Select(identity => identity.RemoteId).Distinct()], target, ct)
            .ConfigureAwait(false);
    }
}
