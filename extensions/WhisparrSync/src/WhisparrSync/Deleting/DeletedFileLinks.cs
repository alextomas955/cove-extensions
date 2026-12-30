using WhisparrSync.Connection;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.LinkTree;
using WhisparrSync.Scene;

namespace WhisparrSync.Deleting;

/// <summary>
/// Takes back the links to files that left the library, and first tells Whisparr about each scene that
/// no video in Cove has any more.
/// </summary>
/// <remarks>
/// A file that Whisparr downloaded into the folders for links is no evidence of a delete. Its name is the
/// same before Cove has imported it as after the library's copy was deleted, so nothing is done
/// about it.
/// </remarks>
internal sealed class DeletedFileLinks(
    TreeSweepStep sweep,
    OwnedScenePort library,
    DownloadedScenePort downloads,
    DeletedFilesState state,
    TimeProvider clock)
{
    // Also how many identifiers one read of the library and one of Whisparr name.
    private const int FoldersInOneBatch = 100;

    /// <summary>
    /// Answers whether a link is left that a later run can remove: its file has to settle first or
    /// could not be read, the file system refused, or Whisparr did not say which files it records.
    /// </summary>
    internal async Task<bool> CleanAsync(
        LinkTarget target,
        DeletedScenes scenes,
        Func<string, bool>? keepsOldLinksOf,
        LinkTally tally,
        CancellationToken ct)
    {
        var linksLeft = false;
        var reading = TimeSpan.Zero;
        var since = clock.GetTimestamp();
        foreach (var batch in sweep.Folders(ct).Chunk(FoldersInOneBatch))
        {
            foreach (var folder in batch)
            {
                linksLeft |= folder.Waiting > 0;
                tally.Add(new LinkRun
                {
                    LinksWaiting = folder.Waiting,
                    NamesNotComposedHere = folder.NotComposedHere,
                });
            }

            // Without the time Whisparr takes to answer, which does not grow with the library.
            reading += clock.GetElapsedTime(since);
            linksLeft |= await RemoveAsync(
                [.. batch.Where(folder => folder.Removable > 0 || folder.RemovableOnceDeleted > 0)],
                target,
                scenes,
                keepsOldLinksOf,
                tally,
                ct)
                .ConfigureAwait(false);
            since = clock.GetTimestamp();
        }

        // Only now, because the link to a deleted file of such a scene would say that the scene was deleted.
        await downloads.ForgetKeptAsync(ct).ConfigureAwait(false);
        state.FoldersRead(reading + clock.GetElapsedTime(since));
        return linksLeft;
    }

    // Answers whether the file system refused to remove a link, or Whisparr did not answer about one.
    private async Task<bool> RemoveAsync(
        IReadOnlyList<SweptFolder> folders,
        LinkTarget target,
        DeletedScenes scenes,
        Func<string, bool>? keepsOldLinksOf,
        LinkTally tally,
        CancellationToken ct)
    {
        string[] named = [.. folders.Select(folder => folder.RemoteId).OfType<string>().Distinct(StringComparer.Ordinal)];
        var owned = await library
            .ReadOwnedAsync(IdentityEndpoint.StandardFor(target.Source), named, ct)
            .ConfigureAwait(false);

        // Handled and counted before: a file of the scene was kept, or Whisparr is still to be told.
        var downloaded = await downloads.DeletedAmongAsync(named, ct).ConfigureAwait(false);
        await scenes.ReadAsync([.. named.Where(id => !owned.Contains(id))], ct).ConfigureAwait(false);

        // Only the scenes that would lose a link and keep another. A converted file has one link until it is
        // linked again, so a library that was converted as a whole costs nothing here.
        string[] losing = keepsOldLinksOf is null
            ? [.. folders
                .Where(folder => folder is { Removable: > 0, KeepsALink: true })
                .Select(folder => folder.RemoteId)
                .OfType<string>()
                .Where(owned.Contains)
                .Distinct(StringComparer.Ordinal)]
            : [];
        var recorded = await RecordedAsync(target.Whisparr, losing, ct).ConfigureAwait(false);
        var linksLeft = recorded.Count < losing.Length;

        // A scene can have a folder under more than one library path, and is told of once.
        foreach (var scene in folders.GroupBy(folder => folder.RemoteId, StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            var isOwned = scene.Key is { } id && owned.Contains(id);
            var isKept = false;
            if (!isOwned && scene.Key is { } left && downloaded.TryGetValue(left, out isKept) && !isKept)
            {
                continue;
            }

            var mayGo = scene.Key is not { } deleted
                || isOwned
                || isKept
                || sweep.HasAFileInTheLibrary(deleted)
                || await scenes.TellAsync(deleted, ct).ConfigureAwait(false);
            if (!mayGo)
            {
                tally.Add(new LinkRun { ScenesNotChanged = 1 });
                continue;
            }

            IReadOnlySet<string>? files = null;
            var isNeeded = isOwned
                && (keepsOldLinksOf?.Invoke(scene.Key) ?? !recorded.TryGetValue(scene.Key, out files));
            linksLeft |= RemoveOf(scene, isOwned, isNeeded, files, tally);
        }

        return linksLeft;
    }

    // Answers whether the file system refused to remove a link.
    private bool RemoveOf(
        IEnumerable<SweptFolder> foldersOfTheScene,
        bool isOwned,
        bool isNeeded,
        IReadOnlySet<string>? recorded,
        LinkTally tally)
    {
        var refused = false;
        foreach (var folder in foldersOfTheScene)
        {
            if (isNeeded || sweep.RemoveLinksIn(folder, isOwned, recorded) is not var (removed, stillThere))
            {
                tally.Add(new LinkRun { LinksWaiting = folder.Removable });
                continue;
            }

            tally.Add(new LinkRun { LinksRemoved = removed, LinksWaiting = stillThere });
            refused |= stillThere > 0;
        }

        return refused;
    }

    // The files that Whisparr records for each scene. A scene has no key where Whisparr did not say, and null
    // where Whisparr does not have it, so nothing in Whisparr needs its links.
    private static async Task<Dictionary<string, IReadOnlySet<string>?>> RecordedAsync(
        WhisparrTarget target, string[] remoteIds, CancellationToken ct)
    {
        var recorded = new Dictionary<string, IReadOnlySet<string>?>(StringComparer.Ordinal);
        if (remoteIds.Length == 0
            || await SceneReader.ReadHeldAsync(remoteIds, target, ct).ConfigureAwait(false) is not { } held)
        {
            return recorded;
        }

        foreach (var remoteId in remoteIds)
        {
            if (!held.TryGetValue(remoteId, out var scene))
            {
                recorded[remoteId] = null;
            }
            else if (scene.InstanceId is { } entityId
                && target.Counted(
                    await target.Instance.ReadRecordedFilesAsync(entityId, ct).ConfigureAwait(false))
                    .Value is { } files)
            {
                recorded[remoteId] = files;
            }
        }

        return recorded;
    }
}
