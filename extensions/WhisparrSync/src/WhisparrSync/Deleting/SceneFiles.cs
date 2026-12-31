using WhisparrSync.Paths;

namespace WhisparrSync.Deleting;

internal enum FilePresence
{
    /// <summary>The user still has a file of the scene, or took its library path out of Cove.</summary>
    Kept,

    /// <summary>
    /// Cove still means to delete a file, cannot read what is at its path, or finds nothing where its
    /// drive may not be connected.
    /// </summary>
    CannotTell,

    Gone,
}

/// <summary>
/// What became of the files that a scene had. Whisparr is told of a delete only where the answer is
/// <see cref="FilePresence.Gone"/>.
/// </summary>
internal sealed class SceneFiles(LibraryRoots libraryRoots, FilesLeavingTheDisk leaving)
{
    /// <summary>
    /// One answer for all <paramref name="paths"/>: one file that is kept is enough, and they are gone
    /// only where each of them is.
    /// </summary>
    /// <param name="scene">What is known of its files.</param>
    /// <param name="paths">Where the files of the scene were.</param>
    /// <param name="ct">Cancels the reading.</param>
    internal async Task<FilePresence> ReadAsync(
        DownloadedScene scene, IEnumerable<string> paths, CancellationToken ct)
    {
        var all = FilePresence.Gone;
        foreach (var path in paths)
        {
            var one = await ReadOneAsync(scene, path, ct).ConfigureAwait(false);
            if (one is FilePresence.Kept)
            {
                return one;
            }

            all = one is FilePresence.CannotTell ? one : all;
        }

        return all;
    }

    /// <summary>
    /// Notes where the file is now, or that it is gone. Where that cannot be told, what was noted before
    /// stays.
    /// </summary>
    /// <param name="file">A file that the video has or had.</param>
    /// <param name="anotherIsThere">Whether the video has a file that is on disk now.</param>
    internal void Note(DownloadedFileEntity file, bool anotherIsThere)
    {
        if (PathText.MostSpecificRoot(file.Path, libraryRoots.Read()) is not { } root)
        {
            return;
        }

        var driveFolder = PathText.FirstFolderBelow(root, file.Path);
        var isThere = FilePathPort.IsThere(file.Path);
        if (isThere is true)
        {
            file.IsGone = false;
            file.DriveFolderNumber = FolderPort.NumberOf(driveFolder) ?? file.DriveFolderNumber;
            file.LibraryFolderNumber =
                FolderPort.Identify(driveFolder)?.Volume == FolderPort.Identify(root)?.Volume
                    ? FolderPort.NumberOf(root)
                    : null;
        }
        else if (isThere is false && anotherIsThere)
        {
            file.IsGone |= !DriveMayBeAway(driveFolder, file.DriveFolderNumber is { } number ? [number] : [])
                || WasRemovedFromTheLibrary(driveFolder, root, file.LibraryFolderNumber);
        }
    }

    private async Task<FilePresence> ReadOneAsync(DownloadedScene scene, string path, CancellationToken ct)
    {
        // Before the look at the disk. Cove takes a file off its list once it is deleted, and one that is
        // deleted between the two would look kept.
        var isLeaving = await leaving.IncludesAsync(path, ct).ConfigureAwait(false);
        var isThere = FilePathPort.IsThere(path);
        if (isThere is false && scene.IsGone(path))
        {
            return FilePresence.Gone;
        }

        if (PathText.MostSpecificRoot(path, libraryRoots.Read()) is not { } root)
        {
            return FilePresence.Kept;
        }

        var driveFolder = PathText.FirstFolderBelow(root, path);

        return isThere switch
        {
            true => isLeaving ? FilePresence.CannotTell : FilePresence.Kept,
            false when !DriveMayBeAway(driveFolder, scene.DriveFolders())
                || WasRemovedFromTheLibrary(driveFolder, root, scene.LibraryFolderOf(path)) => FilePresence.Gone,
            _ => FilePresence.CannotTell,
        };
    }

    // The drive can be mounted at the library path, or at the first folder below it. Cove itself may look at
    // the library path alone before it deletes the records of missing files, so a video on a drive that is
    // away can be deleted.
    //
    // A drive that is not connected leaves an empty folder, or none, as deleting its last file does. Only
    // the folder that held the file still has its number.
    private static bool DriveMayBeAway(string driveFolder, IReadOnlyCollection<long> withTheFiles)
        => FolderPort.IsMissingOrEmpty(driveFolder)
            && !(FolderPort.CanBeListed(driveFolder)
                && FolderPort.NumberOf(driveFolder) is { } number
                && withTheFiles.Contains(number));

    // A folder on the drive of the library path cannot go away without it.
    private static bool WasRemovedFromTheLibrary(string driveFolder, string root, long? libraryFolder)
        => libraryFolder is { } number
            && FilePathPort.IsThere(driveFolder) is false
            && FolderPort.NumberOf(root) == number;
}
