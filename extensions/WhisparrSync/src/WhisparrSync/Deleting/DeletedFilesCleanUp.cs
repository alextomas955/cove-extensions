using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.LinkTree;
using WhisparrSync.Options;

namespace WhisparrSync.Deleting;

/// <summary>
/// Takes back the links to files that left the library, and first tells Whisparr about each scene
/// that no video in Cove has any more. Whisparr downloads a monitored scene again once its file is
/// gone.
/// </summary>
/// <remarks>
/// A file that Whisparr downloaded into these folders is no evidence of a delete. Its name is the
/// same before Cove has imported it as after the library's copy was deleted, so nothing is done
/// about it.
/// </remarks>
internal sealed class DeletedFilesCleanUp(
    TreeSweepStep sweep,
    OwnedScenePort library,
    OptionsStore options,
    FilesLeavingTheDisk leaving,
    DeletedFilesState state,
    TimeProvider clock)
{
    // Also how many identifiers one read of the library and one of Whisparr name.
    private const int FoldersInOneBatch = 100;

    /// <param name="everySceneIsPlaced">
    /// Whether every scene the library has is linked at its current file. Where not, the last link
    /// of a scene the library still has is left for the library sync: removed before the file that
    /// took its place is linked, it would make Whisparr download the scene.
    /// </param>
    internal async Task<LinkRun> RunAsync(LinkTarget target, bool everySceneIsPlaced, CancellationToken ct)
    {
        var tally = new LinkTally();
        var finished = false;
        state.Take();
        try
        {
            var ending = await RunReport.EndingOfAsync(
                async () =>
                {
                    var stillLeaving = await leaving.AnyLeftAfterWaitAsync(ct).ConfigureAwait(false);
                    var linksLeft = await CleanAsync(target, everySceneIsPlaced, tally, ct).ConfigureAwait(false);
                    finished = !stillLeaving && !linksLeft && tally.Total.ScenesNotChanged == 0;
                },
                ct).ConfigureAwait(false);
            return tally.Total with { Ending = ending };
        }
        finally
        {
            if (!finished)
            {
                state.Leave();
            }
        }
    }

    // Answers whether a link is left that the next run can remove: its file has to settle first, or
    // the file system refused.
    private async Task<bool> CleanAsync(
        LinkTarget target, bool everySceneIsPlaced, LinkTally tally, CancellationToken ct)
    {
        var scenes = new DeletedScenes(
            target.Whisparr, (await options.LoadAsync(ct).ConfigureAwait(false)).DeletedFileBehavior, tally);
        var linksLeft = false;
        var reading = TimeSpan.Zero;
        var since = clock.GetTimestamp();
        foreach (var batch in sweep.Folders(ct).Chunk(FoldersInOneBatch))
        {
            foreach (var folder in batch)
            {
                linksLeft |= folder.WaitingToSettle > 0;
                tally.Add(new LinkRun
                {
                    LinksWaiting = folder.WaitingToSettle,
                    NamesNotComposedHere = folder.NotComposedHere,
                });
            }

            // Without the time Whisparr takes to answer, which does not grow with the library.
            reading += clock.GetElapsedTime(since);
            linksLeft |= await RemoveAsync(
                [.. batch.Where(folder => folder.Removable > 0)], target, scenes, everySceneIsPlaced, tally, ct)
                .ConfigureAwait(false);
            since = clock.GetTimestamp();
        }

        state.FoldersRead(reading + clock.GetElapsedTime(since));
        return linksLeft;
    }

    // Answers whether the file system refused to remove a link.
    private async Task<bool> RemoveAsync(
        IReadOnlyList<SweptFolder> folders,
        LinkTarget target,
        DeletedScenes scenes,
        bool everySceneIsPlaced,
        LinkTally tally,
        CancellationToken ct)
    {
        string[] named = [.. folders.Select(folder => folder.RemoteId).OfType<string>().Distinct(StringComparer.Ordinal)];
        var owned = await library
            .ReadOwnedAsync(IdentityEndpoint.StandardFor(target.Source), named, ct)
            .ConfigureAwait(false);
        await scenes.ReadAsync([.. named.Where(id => !owned.Contains(id))], ct).ConfigureAwait(false);

        var refused = false;

        // A scene can have a folder under more than one library path, and is told of once.
        foreach (var scene in folders.GroupBy(folder => folder.RemoteId, StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            var isOwned = scene.Key is { } id && owned.Contains(id);
            var mayGo = scene.Key is not { } deleted
                || isOwned
                || await scenes.TellAsync(deleted, ct).ConfigureAwait(false);
            if (!mayGo)
            {
                tally.Add(new LinkRun { ScenesNotChanged = 1 });
                continue;
            }

            foreach (var folder in scene)
            {
                if (isOwned && !everySceneIsPlaced && !folder.HoldsALinkInUse)
                {
                    tally.Add(new LinkRun { LinksWaiting = folder.Removable });
                    continue;
                }

                var (removed, stillThere) = sweep.RemoveLinksIn(folder);
                tally.Add(new LinkRun { LinksRemoved = removed, LinksWaiting = stillThere });
                refused |= stillThere > 0;
            }
        }

        return refused;
    }
}
