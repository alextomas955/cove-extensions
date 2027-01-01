using WhisparrSync.ChangedIds;
using WhisparrSync.Paths;

namespace WhisparrSync.Linking;

/// <summary>Has a scene in Whisparr record no file any more. The file stays where it is.</summary>
internal static class FileRelease
{
    private const string EmptyFolder = "without a file ";

    /// <param name="pass">The run.</param>
    /// <param name="entityId">Whisparr's own ID of the scene.</param>
    /// <param name="path">The folder that Whisparr uses for the scene.</param>
    /// <param name="hasFile">Whether Whisparr records a file for it, or null where that is not known.</param>
    /// <param name="ct">Stops the run.</param>
    // An import that is still queued would find the scene in the empty folder, and copy the file there.
    //
    // The folder is in a root folder, because Whisparr chooses the one for a later download in the root folder
    // that the scene is in. Whisparr deletes a file in the folder with the record. So the name is a new one each
    // time, which no folder has.
    internal static async Task<SceneLeft> ReleaseAsync(
        LinkPass pass, int entityId, string path, bool? hasFile, CancellationToken ct)
    {
        string[] roots = [.. pass.InstanceRoots.Select(root => root.Path)];
        if ((PathText.MostSpecificRoot(path, roots) ?? roots.FirstOrDefault()) is not { } root
            || PathText.CandidateUnder(root, $"{EmptyFolder}{Guid.NewGuid():N}") is not { } empty)
        {
            return SceneLeft.Later;
        }

        if (hasFile is false && PathText.LeafOf(path).StartsWith(EmptyFolder, StringComparison.Ordinal))
        {
            return SceneLeft.Done;
        }

        var target = pass.Whisparr;
        var commands = target.Counted(
            await target.Instance.ReadSceneRefreshesAsync([entityId], ct).ConfigureAwait(false));
        if (commands.Value?.Imports.ContainsKey(entityId) is not false)
        {
            return SceneLeft.Unanswered;
        }

        var left = target.Counted(
            await target.Instance.LeaveFilesAsync(entityId, root, empty, ct).ConfigureAwait(false));
        return left switch
        {
            { Taken: true } => SceneLeft.Done,
            { NotAnswered: true } => SceneLeft.Unanswered,
            _ => SceneLeft.Later,
        };
    }
}
