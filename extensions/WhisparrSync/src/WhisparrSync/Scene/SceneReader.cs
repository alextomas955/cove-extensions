using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

internal sealed record SceneGround(SceneVerbTarget Resolved, SceneOnInstance Row);

internal sealed record SceneExclusionGround(SceneVerbTarget Resolved, SceneExclusionLookup Held);

internal sealed class SceneReader(EntityIdentityPort identities)
{
    // The identity comes from the library's own stored row and is bounded here, the last point
    // before a request.
    internal async Task<(SceneVerbTarget? Resolved, RefusalKind Refusal)>
        ResolveAsync(
            int coveId,
            WhisparrTarget? connected,
            CancellationToken ct)
    {
        if (connected is not { } target)
        {
            return (null, RefusalKind.NotConfigured);
        }

        if (target.Source is not { } source)
        {
            return (null, RefusalKind.DidNotReachWhisparr);
        }

        var identity = await identities.ResolveSceneAsync(coveId, source, ct)
            .ConfigureAwait(false);
        if (identity.Value is not { } remoteId)
        {
            return (null, identity.Refusal.Kind);
        }

        if (!RouteInput.IsBoundedSceneId(remoteId))
        {
            return (null, RefusalKind.NoIdentityInThisNamespace);
        }

        return (new SceneVerbTarget(target, remoteId), RefusalKind.None);
    }

    internal async Task<(SceneGround? Ground, RefusalKind Refusal)>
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
            ? (new SceneGround(resolved, row), RefusalKind.None)
            : (null, RefusalKind.DidNotReachWhisparr);
    }

    // The scene is not read, because an exclusion does not depend on whether Whisparr holds it now.
    internal async Task<(SceneExclusionGround? Ground, RefusalKind Refusal)>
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
            ? (new SceneExclusionGround(resolved, held), RefusalKind.None)
            : (null, RefusalKind.DidNotReachWhisparr);
    }

    // One exclusion read for a whole selection.
    internal async Task<WhisparrAnswer<IReadOnlySet<string>>> ReadSelectionExclusionsAsync(
        IReadOnlyList<int> coveIds,
        WhisparrTarget target,
        CancellationToken ct)
    {
        if (target.Source is not { } source)
        {
            return new WhisparrAnswer<IReadOnlySet<string>>(WhisparrOutcome.NoAnswer, null, null);
        }

        var identified = await identities.ResolveScenesAsync(coveIds, source, ct).ConfigureAwait(false);

        return await target.Instance
            .ReduceExclusionsAsync([.. identified.Select(scene => scene.RemoteId)], ct)
            .ConfigureAwait(false);
    }

    // Null where Whisparr did not say what it holds. An identifier with no key is a scene it does
    // not hold.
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

        var identified = await identities.ResolveScenesAsync(coveIds, source, ct).ConfigureAwait(false);

        return await ReadHeldAsync(
            [.. identified.Select(scene => scene.RemoteId).Distinct()], target, ct)
            .ConfigureAwait(false);
    }
}
