using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

/// <summary>Moves Whisparr's record of one scene to the folder that holds the links to its files.</summary>
/// <remarks>
/// Sent only once the folder and its links exist. Whisparr rewrites its records of the files to the new
/// folder without a look at it, so a move sent earlier leaves it with files at paths where nothing is.
/// The links left in the old folder are taken back at the end of a library sync.
/// </remarks>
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
            await target.Instance.MoveEntityFolderAsync(sceneId, intended.RootFolderPath, intended.OnInstance, ct)
                .ConfigureAwait(false));

        return new TreeRelocation(moved.Taken ? RelocationAct.Moved : RelocationAct.Declined, moved);
    }

    // Whisparr answers its own spelling of the folder, and Cove composed the other one. Compared
    // literally, D:\Media never matches d:\media, and every run would move the scene again.
    private static bool SamePlace(string heldAt, string intended)
        => string.Equals(PathText.Normalize(heldAt), PathText.Normalize(intended), StringComparison.OrdinalIgnoreCase);
}
