using WhisparrSync.ChangedIds;
using WhisparrSync.Deleting;
using WhisparrSync.Jobs;
using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Linking;

/// <summary>What the scenes of one pass cost Whisparr in reads of its folders.</summary>
internal sealed class FolderReads
{
    /// <summary>
    /// Scenes whose folder Whisparr read for that scene alone, since the last try to move many together.
    /// </summary>
    internal int Alone { get; set; }

    /// <summary>How many of those it takes to try. It grows with each try that a waiting file stopped.</summary>
    internal int MostAlone { get; set; } = ScenesMovedTogether.MostReadAlone;

    /// <summary>Whisparr's own ids of the scenes that were moved before their turn.</summary>
    internal HashSet<int> MovedTogether { get; } = [];
}

/// <summary>
/// Has Whisparr find the files of many scenes with one read, where their files are at new places.
/// </summary>
/// <remarks>
/// Whisparr reads the folder of one scene, or the folders of everything it has. For one scene it also examines
/// each file in the folder that no scene records. After a rename of a whole studio those are all its files, so a
/// read for each scene takes hours. One read of all folders examines each file once.
/// </remarks>
internal sealed class ScenesMovedTogether(
    ScenePlaces places, ChangedIdPort changed, DownloadedMoviePort movies, JobQueue jobs)
{
    // One read of all folders costs more than a few reads of one, because it covers the whole library.
    internal const int MostReadAlone = 5;

    internal const string Moving = "Telling Whisparr where the files of many scenes are.";

    internal const string Reading = "Waiting for Whisparr to read its folders again.";

    internal const string Linking = "Linking your files.";

    private const int ScenesInOneRead = 100;

    /// <summary>
    /// Moves those of <paramref name="scenes"/> whose files are at a new place, once this pass had Whisparr read
    /// many folders for one scene each. The pass then finds them settled at their turn. A scene that is not moved
    /// here is moved at its turn, which also counts why it could not be.
    /// </summary>
    /// <param name="pass">The run.</param>
    /// <param name="scenes">Reads the scenes of the pass. Those of every changed video are added to them.</param>
    /// <param name="ct">Stops the run.</param>
    /// <returns>Whether it is done for these scenes.</returns>
    internal async Task<bool> RunWhereManyAsync(
        LinkPass pass, Func<IAsyncEnumerable<string>> scenes, CancellationToken ct)
    {
        if (pass.Reads.Alone < pass.Reads.MostAlone)
        {
            return false;
        }

        pass.Reads.Alone = 0;
        if (!await IsEveryFileKnownAsync(pass, ct).ConfigureAwait(false))
        {
            pass.Reads.MostAlone *= 2;
            return false;
        }

        pass.Progress?.Report(0d, Moving);
        var instance = pass.Whisparr.Instance;
        var isReadNeeded = false;
        var isLeftOut = false;
        try
        {
            await foreach (var asked in ChangedScenes(pass, ct).Concat(scenes()).Chunk(ScenesInOneRead)
                .WithCancellation(ct).ConfigureAwait(false))
            {
                pass.Whisparr.Unanswered.ThrowIfStopped();
                var held = pass.Whisparr.Counted(
                    await instance.ReadHeldSceneCardsAsync(asked, ct).ConfigureAwait(false)).Value;
                foreach (var remoteId in held is null ? [] : asked)
                {
                    if (held!.GetValueOrDefault(remoteId) is { } card
                        && await NewPlaceAsync(pass, remoteId, card, ct).ConfigureAwait(false) is { } file)
                    {
                        // Before the move, which Whisparr can have done where its answer is lost.
                        isReadNeeded = true;
                        await MoveAsync(pass, card, file, ct).ConfigureAwait(false);
                    }
                }
            }
        }
        finally
        {
            // Also for a run that is stopped, because until the read Whisparr names files that are not there.
            // Other files can have moved since the first check. The scenes are then read alone at their turn, or
            // by the next sync where the run is stopped.
            isLeftOut = isReadNeeded && !await IsEveryFileKnownAsync(pass, CancellationToken.None).ConfigureAwait(false);
            if (isReadNeeded && !isLeftOut)
            {
                pass.Progress?.Report(0d, Reading);
                await instance.RescanEveryFolderAsync(ct).ConfigureAwait(false);
            }

            pass.Progress?.Report(0d, Linking);
        }

        return !isLeftOut;
    }

    // The read drops the record of each file that is not where Whisparr has it, also of a scene or movie outside
    // this pass. Its quality and release group would be lost, and Whisparr could download it again.
    private async Task<bool> IsEveryFileKnownAsync(LinkPass pass, CancellationToken ct)
    {
        // Renamer moves files, also while a library sync runs.
        if (jobs.IsAnotherExtensionAtWork() || await movies.MovedAfterAsync(string.Empty, ct).ConfigureAwait(false) is not null)
        {
            return false;
        }

        // An old scene gives up its file in any case. So does a scene whose file is where Whisparr cannot use it.
        return await changed.ReadAsync(pass.Target.Source, videoId: null, ct)
            .Where(video => video.OldRemoteIds.Count == 0)
            .AllAsync(
                async (video, stop) => await places.FindAsync(pass, video.RemoteId, stop).ConfigureAwait(false)
                    is { Unread: null, Why.FilesNotOnDisk: 0 },
                ct)
            .ConfigureAwait(false);
    }

    private IAsyncEnumerable<string> ChangedScenes(LinkPass pass, CancellationToken ct)
        => changed.ReadAsync(pass.Target.Source, videoId: null, ct).Select(video => video.RemoteId);

    // Null where Whisparr has the right file, or would take the file of another video.
    private async Task<PlacedFile?> NewPlaceAsync(
        LinkPass pass, string remoteId, WhisparrHeldCard card, CancellationToken ct)
    {
        if (card is not { HasFile: true, InstanceId: not null, Path: { } folder, FileName: { } name })
        {
            return null;
        }

        var files = (await places.FindAsync(pass, remoteId, ct).ConfigureAwait(false)).Files;
        var here = SceneGiving.InFolder(files, folder);
        if (files.Count == 0 || here.Exists(file => file.Name == name))
        {
            return null;
        }

        var file = here.Count > 0 ? here[0] : files[0];
        return SceneGiving.IsNameOfAnotherFile(files, file, name) ? null : file;
    }

    private static async Task MoveAsync(LinkPass pass, WhisparrHeldCard card, PlacedFile file, CancellationToken ct)
    {
        if (PathText.IsSame(card.Path, file.Folder))
        {
            return;
        }

        var entityId = card.InstanceId!.Value;
        var (moved, _) = await pass.Whisparr.Instance
            .PutSceneFolderAsync(entityId, file.RootFolderPath, file.Folder, ct).ConfigureAwait(false);
        if (pass.Whisparr.Counted(moved).Taken)
        {
            pass.Reads.MovedTogether.Add(entityId);
        }
    }
}
