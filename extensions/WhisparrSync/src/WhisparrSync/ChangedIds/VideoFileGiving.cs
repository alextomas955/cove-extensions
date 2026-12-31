using WhisparrSync.Library;
using WhisparrSync.Linking;

namespace WhisparrSync.ChangedIds;

/// <summary>
/// <c>Answered</c> is false where a later try can end otherwise, and <c>Taken</c> is true where Whisparr
/// took the files or records them.
/// </summary>
internal readonly record struct GivenFiles(bool Answered, bool Taken);

internal sealed class VideoFileGiving(EntityFiles files, SceneHandOver handOver)
{
    /// <summary>Links the files of a video and gives them to a scene that it has. Null where it has no
    /// file.</summary>
    // Whether Whisparr took them is read from a tally of that scene alone. The tally counts for the run also
    // where the scene was stopped.
    internal async Task<GivenFiles?> GiveAsync(LinkPass pass, int videoId, string remoteId, CancellationToken ct)
    {
        if (await files.FolderOfAsync(videoId, ct).ConfigureAwait(false) is not { } folder)
        {
            return null;
        }

        var ofScene = pass with { Tally = new LinkTally() };
        try
        {
            var answered = await handOver.HandOverAsync(ofScene, folder, remoteId, onlyFile: null, ct)
                .ConfigureAwait(false) is null;
            return new GivenFiles(answered, ofScene.Tally.Total.FilesAttached > 0);
        }
        finally
        {
            pass.Tally.Add(ofScene.Tally.Total);
        }
    }
}
