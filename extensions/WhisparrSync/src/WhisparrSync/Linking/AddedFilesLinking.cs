using WhisparrSync.Addressing;
using WhisparrSync.Jobs;
using WhisparrSync.Options;

namespace WhisparrSync.Linking;

/// <summary>Why files are left after a run over the new files.</summary>
internal enum AddedFilesLeft
{
    /// <summary>The run read as many pages as one run reads.</summary>
    MoreFiles,

    /// <summary>The run stopped at a scene whose answer could not be read.</summary>
    UnreadAnswer,
}

/// <summary>Links the scenes whose files Cove added, and then the scenes Cove identified since.</summary>
/// <remarks>
/// The second pass is for a file an earlier run passed while its scene had no identifier. The position
/// moves after each page Whisparr answered for in full, so a stop keeps what was linked and the next run
/// starts after it. A scene whose answer could not be read stops the run just before it, and the next run
/// tries it again.
/// </remarks>
internal sealed class AddedFilesLinking(
    AddedFilesReader added,
    AddedFilesPosition position,
    ReportedRootPort reportedRoots,
    AddedFilesHandOver scenes,
    AddedFilesLinkState state,
    LinkingSizes sizes,
    TimeProvider clock)
{
    // So a scan that added a large share of the library leaves the rest to later runs.
    internal const int PagesInOneRun = 10;

    // Longer than Cove takes to save one scene. Two saves at once can commit their rows out of number
    // order, so a lower row can still be on its way when the last one is read.
    private static readonly TimeSpan IdentifierSaveAllowance = TimeSpan.FromSeconds(2);

    // The identifier rows are read up to the last one there is at the start. A row added later is left to
    // the run that its own update starts. The first run only records that last row, because its pass over
    // the files reaches every file added since the setting was turned on.
    internal async Task<(LinkRun Run, AddedFilesLeft? Left)> RunAsync(
        LinkTarget target, LinkAfterScanMark after, bool afterScan, CancellationToken ct)
    {
        try
        {
            var lastRow = await added.LastIdentifierRowAsync(ct).ConfigureAwait(false);
            state.ReadsThrough = lastRow;
            if (after.Identified is null)
            {
                await position.StartIdentifiedAtAsync(lastRow, ct).ConfigureAwait(false);
            }

            if (await reportedRoots.ReadAsync(ct).ConfigureAwait(false) is not { } instanceRoots)
            {
                return (LinkRun.RootsUnread, null);
            }

            var run = new AddedFilesRun(new LinkPass(target, instanceRoots, new LinkTally()), afterScan);
            try
            {
                var left = await LinkEachAsync(run, after, lastRow, ct).ConfigureAwait(false);
                return (run.Pass.Tally.Total, left);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return (run.Pass.Tally.Total with { Ending = RunEnding.Cancelled }, null);
            }
        }
        finally
        {
            state.ReadsThrough = 0;
        }
    }

    private async Task<AddedFilesLeft?> LinkEachAsync(
        AddedFilesRun run, LinkAfterScanMark after, int lastRow, CancellationToken ct)
    {
        if (after.Identified is not { RowId: var readRow } || readRow < lastRow)
        {
            await Task.Delay(IdentifierSaveAllowance, clock, ct).ConfigureAwait(false);
        }

        var left = await LinkPagesAsync(
                run,
                after.Files,
                after.Files.FailedAt,
                end: null,
                (from, take) => added.FilesAfterAsync(from, take, ct),
                (at, failed) => position.MoveFilesAsync(at with { FailedAt = failed }, ct),
                ct)
            .ConfigureAwait(false);
        if (left is AddedFilesLeft.UnreadAnswer || after.Identified is not { } identified)
        {
            return left;
        }

        return await LinkPagesAsync(
                run,
                identified,
                identified.FailedAt,
                end: new IdentifierCursor { RowId = lastRow },
                (from, take) => added.IdentifierRowsAfterAsync(from, after.SinceUtc, lastRow, take, ct),
                (at, failed) => position.MoveIdentifiedAsync(at with { FailedAt = failed }, ct),
                ct)
            .ConfigureAwait(false) ?? left;
    }

    // One pass, a page at a time. end is the position after the last page, null for that of its last entry.
    private async Task<AddedFilesLeft?> LinkPagesAsync<TCursor>(
        AddedFilesRun run,
        TCursor after,
        FailedAt? failed,
        TCursor? end,
        Func<TCursor, int, Task<IReadOnlyList<AddedEntry<TCursor>>>> readAfter,
        Func<TCursor, FailedAt?, Task> moveTo,
        CancellationToken ct)
        where TCursor : class
    {
        for (var page = 0; page < PagesInOneRun; page++)
        {
            var entries = await readAfter(after, sizes.AddedFilesInOnePage).ConfigureAwait(false);
            var isLastPage = entries.Count < sizes.AddedFilesInOnePage;
            if (await scenes.HandOverPageAsync(run, [.. entries.Select(entry => entry.VideoId)], ct)
                .ConfigureAwait(false) is { } failing)
            {
                var stopped = run.StoppedAt(failing.Unread, failed);
                if (!scenes.StepsPast(run, failing, stopped.Runs))
                {
                    await moveTo(failing.Index == 0 ? after : entries[failing.Index - 1].At, stopped)
                        .ConfigureAwait(false);
                    return AddedFilesLeft.UnreadAnswer;
                }

                after = entries[failing.Index].At;
                isLastPage = false;
            }
            else
            {
                after = EndOf(entries, isLastPage, end) ?? after;
            }

            failed = null;
            await moveTo(after, null).ConfigureAwait(false);
            if (isLastPage)
            {
                return null;
            }
        }

        return (await readAfter(after, 1).ConfigureAwait(false)).Count > 0 ? AddedFilesLeft.MoreFiles : null;
    }

    // Null for an empty page that leaves the position where it is.
    private static TCursor? EndOf<TCursor>(
        IReadOnlyList<AddedEntry<TCursor>> entries, bool isLastPage, TCursor? end)
        where TCursor : class
    {
        if (isLastPage && end is not null)
        {
            return end;
        }

        return entries.Count > 0 ? entries[^1].At : null;
    }
}
