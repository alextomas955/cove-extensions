using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

/// <summary>One scene, by its ID in the metadata source, on the Whisparr it is asked about.</summary>
internal sealed record SceneVerbTarget(WhisparrTarget Target, string RemoteId)
{
    // Null where the read established nothing, which is not the instance reporting that it holds no
    // entry.
    internal async Task<SceneOnInstance?> ReadRowAsync(CancellationToken ct)
        => Target.Counted(
            await Target.Instance.ReadSceneByRemoteIdAsync(RemoteId, ct)
                .ConfigureAwait(false)).Value;

    internal async Task<WhisparrAnswer<SceneExclusionLookup>> FindExclusionAsync(CancellationToken ct)
        => Target.CountedWhereRead(
            await Target.Instance.FindSceneExclusionAsync(RemoteId, ct).ConfigureAwait(false));

    // An add, a monitor and a search are refused on an excluded scene, because the instance would
    // take each of them. A selection passes the list it read once for the whole run; a single
    // scene reads the list for itself. A list that did not arrive whole refuses the verb, since it
    // cannot say the scene is not excluded.
    internal async Task<SceneRefusalKind> ExclusionRefusalAsync(
        WhisparrAnswer<IReadOnlySet<string>>? selection, CancellationToken ct)
    {
        var excluded = selection is null
            ? IsNamed((await FindExclusionAsync(ct).ConfigureAwait(false)).Value)
            : selection.Value?.Contains(RemoteId);

        return excluded switch
        {
            null => SceneRefusalKind.DidNotReachWhisparr,
            true => SceneRefusalKind.SceneIsExcluded,
            false => SceneRefusalKind.None,
        };

        static bool? IsNamed(SceneExclusionLookup? listed) => listed is null ? null : listed.ExclusionId is not null;
    }
}
