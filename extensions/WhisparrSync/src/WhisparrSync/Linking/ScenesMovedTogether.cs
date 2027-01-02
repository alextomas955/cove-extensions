using WhisparrSync.ChangedIds;
using WhisparrSync.Deleting;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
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

    /// <summary>How many of those it takes to try. It grows with each try that did not work.</summary>
    internal int MostAlone { get; set; } = ScenesMovedTogether.MostReadAlone;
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
    ScenePlaces places, ChangedIdPort changed, MovedMovies movies, LibrarySceneIdentityPort library, JobQueue jobs)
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
        var isDone = await IsEveryFileKnownAsync(pass, ct).ConfigureAwait(false)
            && await MoveAndReadAsync(pass, scenes, ct).ConfigureAwait(false);
        pass.Reads.MostAlone *= isDone ? 1 : 2;
        return isDone;
    }

    private async Task<bool> MoveAndReadAsync(
        LinkPass pass, Func<IAsyncEnumerable<string>> scenes, CancellationToken ct)
    {
        pass.Say(Moving);
        try
        {
            var isReadNeeded = false;
            await foreach (var asked in ChangedScenes(pass, ct).Concat(scenes()).Chunk(ScenesInOneRead)
                .WithCancellation(ct).ConfigureAwait(false))
            {
                pass.Whisparr.Unanswered.ThrowIfStopped();
                if (await MoveEachAsync(pass, asked, ct).ConfigureAwait(false) is not { } isOneMoved)
                {
                    return false;
                }

                isReadNeeded |= isOneMoved;
            }

            if (!isReadNeeded)
            {
                return true;
            }

            // An import beside a read gives the scene two records of its file. Other files can have moved since
            // the first check, also during the wait for the imports.
            pass.Say(Reading);
            var instance = pass.Whisparr.Instance;
            return HasEnded(pass, await instance.ImportsEndAsync(mostReads: null, ct).ConfigureAwait(false))
                && await IsEveryFileKnownAsync(pass, ct).ConfigureAwait(false)
                && HasEnded(pass, await instance.RescanEveryFolderAsync(ct).ConfigureAwait(false));
        }
        finally
        {
            if (pass.Synced is { } synced)
            {
                synced.Report();
            }
            else
            {
                pass.Say(Linking);
            }
        }
    }

    private static bool HasEnded(LinkPass pass, WhisparrAnswer<bool?> waited)
        => pass.Whisparr.Counted(waited) switch
        {
            { Value: true } => true,
            { Taken: false, Outcome: not WhisparrOutcome.NoAnswer } => false,
            _ => throw pass.Whisparr.Unanswered.Stop(),
        };

    // Whether the file of one of the scenes is at a new place. Null at the first scene that Whisparr was not told
    // of. The scenes are then read alone at their turn.
    private async Task<bool?> MoveEachAsync(LinkPass pass, string[] asked, CancellationToken ct)
    {
        if (pass.Whisparr.Counted(
            await pass.Whisparr.Instance.ReadHeldSceneCardsAsync(asked, ct).ConfigureAwait(false)).Value
            is not { } held)
        {
            return null;
        }

        var isOneMoved = false;

        // A changed video can also be one of the scenes of the pass.
        foreach (var remoteId in asked.Distinct())
        {
            if (held.GetValueOrDefault(remoteId)
                is not { HasFile: true, InstanceId: not null, Path: not null, FileName: not null } card)
            {
                continue;
            }

            var place = await places.FindAsync(pass, remoteId, ct).ConfigureAwait(false);
            if (NewPlaceOf(card, place.Files) is { } file)
            {
                isOneMoved = true;
                if (!await MoveAsync(pass, card, file, ct).ConfigureAwait(false))
                {
                    return null;
                }
            }
            else if (place.Unread is not null)
            {
                return null;
            }
        }

        return isOneMoved;
    }

    // The read drops the record of each file that is not where Whisparr has it, also of a scene or movie outside
    // this pass. Its quality and release group would be lost, and Whisparr could download it again.
    private async Task<bool> IsEveryFileKnownAsync(LinkPass pass, CancellationToken ct)
    {
        // It moves files, also while a library sync runs.
        if (jobs.IsRenamerAtWork()
            || await movies.CanOneLoseItsFileAsync(pass, ct).ConfigureAwait(false)
            || await CanAnAwayFolderLoseItsFilesAsync(pass, ct).ConfigureAwait(false))
        {
            return false;
        }

        // A scene whose file is where Whisparr cannot use it gives up its file in any case.
        return await changed.ReadAsync(pass.Target.Source, videoId: null, ct)
            .AllAsync(
                async (video, stop) => await places.FindAsync(pass, video.RemoteId, stop).ConfigureAwait(false)
                    is { Unread: null, Why.FilesNotOnDisk: 0 },
                ct)
            .ConfigureAwait(false);
    }

    // Whisparr keeps its records where a whole root folder is missing. It cannot tell a folder in it that is on
    // another drive from a deleted one.
    private async Task<bool> CanAnAwayFolderLoseItsFilesAsync(LinkPass pass, CancellationToken ct)
    {
        await foreach (var stored in library.StoredInMissingFolders(pass.Target.Source, ct)
            .Chunk(ScenesInOneRead).WithCancellation(ct).ConfigureAwait(false))
        {
            foreach (var key in stored.Where(MovieKey.Is))
            {
                if (await movies.CanLoseItsFileAsync(pass, key, ct).ConfigureAwait(false))
                {
                    return true;
                }
            }

            string[] scenes = [.. stored.Where(id => !MovieKey.Is(id))];
            if (pass.Whisparr.Counted(
                await pass.Whisparr.Instance.ReadHeldSceneCardsAsync(scenes, ct).ConfigureAwait(false)).Value
                is not { } held)
            {
                return true;
            }

            foreach (var (remoteId, card) in held.Where(scene => scene.Value.HasFile is not false))
            {
                // Whisparr can have another file of the video, which is there.
                var place = await places.FindAlsoOfOldScenesAsync(pass, remoteId, ct).ConfigureAwait(false);
                if (!SceneGiving.IsOneRecorded(place.Files, card))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private IAsyncEnumerable<string> ChangedScenes(LinkPass pass, CancellationToken ct)
        => changed.ReadAsync(pass.Target.Source, videoId: null, ct).Select(video => video.RemoteId);

    // Null where Whisparr has the right file. Also null where it would take the file of another video in the new
    // folder. Such a scene gets its file at its turn.
    private static PlacedFile? NewPlaceOf(WhisparrHeldCard card, IReadOnlyList<PlacedFile> files)
    {
        if (files.Count == 0 || SceneGiving.IsOneRecorded(files, card))
        {
            return null;
        }

        var here = SceneGiving.InFolder(files, card.Path);
        var file = here.Count > 0 ? here[0] : files[0];
        return SceneGiving.IsNameOfAnotherFile(files, file, card.FileName) ? null : file;
    }

    private static async Task<bool> MoveAsync(
        LinkPass pass, WhisparrHeldCard card, PlacedFile file, CancellationToken ct)
    {
        if (PathText.IsSame(card.Path, file.Folder))
        {
            return true;
        }

        var (moved, _) = await pass.Whisparr.Instance
            .PutSceneFolderAsync(card.InstanceId!.Value, file.RootFolderPath, file.Folder, ct).ConfigureAwait(false);
        var isMoved = pass.Whisparr.Counted(moved).Taken;
        pass.Tally.Add(new LinkRun { ScenesMoved = isMoved ? 1 : 0 });
        return isMoved;
    }
}
