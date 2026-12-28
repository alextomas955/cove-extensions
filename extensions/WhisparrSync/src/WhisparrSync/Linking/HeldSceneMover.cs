using WhisparrSync.Connection;
using WhisparrSync.LinkTree;
using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

internal enum RelocationAct
{
    AlreadyThere,

    /// <summary>Whisparr did not say where it records the scene, so nothing was sent.</summary>
    NothingToCompare,

    Moved,

    /// <summary>The scene is still recorded where none of its files are.</summary>
    Declined,
}

internal sealed record TreeRelocation(RelocationAct Act, WhisparrAnswer<RegisteredScene>? Answer)
{
    // An answer past the read limit does not say whether the scene moved.
    internal bool Refused
        => Act is RelocationAct.Declined
            && Answer?.Outcome is not (WhisparrOutcome.NoAnswer or WhisparrOutcome.TooLarge);

    internal static TreeRelocation NothingToCompare { get; } = new(RelocationAct.NothingToCompare, null);

    internal static TreeRelocation AlreadyThere { get; } = new(RelocationAct.AlreadyThere, null);
}

/// <summary>
/// Moves Whisparr's record of one scene to the folder that holds the links to its files. Send it
/// only once the folder and its links exist: Whisparr rewrites its records without looking at the
/// folder. <see cref="TreeSweepStep"/> takes back a link left in the old folder.
/// </summary>
internal static class HeldSceneMover
{
    internal static async Task<TreeRelocation> MoveAsync(
        WhisparrTarget target, SceneOnInstance held, AddressedTree intended, CancellationToken ct)
    {
        if (held is not { InstanceId: { } sceneId, Path: { } heldAt })
        {
            return TreeRelocation.NothingToCompare;
        }

        if (SamePlace(heldAt, intended.OnInstance))
        {
            return TreeRelocation.AlreadyThere;
        }

        var moved = target.Counted(
            await target.Instance.MoveSceneFolderAsync(sceneId, intended.RootFolderPath, intended.OnInstance, ct)
                .ConfigureAwait(false));

        return new TreeRelocation(moved.Taken ? RelocationAct.Moved : RelocationAct.Declined, moved);
    }

    // Whisparr answers its own spelling of the folder. Compared literally, D:\Media never matches
    // d:\media, and every run would move the scene again.
    private static bool SamePlace(string heldAt, string intended)
        => string.Equals(PathText.Normalize(heldAt), PathText.Normalize(intended), StringComparison.OrdinalIgnoreCase);
}
