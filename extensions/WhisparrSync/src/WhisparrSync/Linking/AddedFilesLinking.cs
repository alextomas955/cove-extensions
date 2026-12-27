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
            if (after.IdentifiedAfterRow is null)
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
        if (after.IdentifiedAfterRow is not { } readRow || readRow < lastRow)
        {
            await Task.Delay(IdentifierSaveAllowance, clock, ct).ConfigureAwait(false);
        }

        var left = await LinkFilesAsync(run, after, ct).ConfigureAwait(false);
        return left is AddedFilesLeft.UnreadAnswer
            ? left
            : await LinkIdentifiedAsync(run, after, lastRow, ct).ConfigureAwait(false) ?? left;
    }

    private async Task<AddedFilesLeft?> LinkFilesAsync(
        AddedFilesRun run, LinkAfterScanMark after, CancellationToken ct)
    {
        for (var page = 0; page < PagesInOneRun; page++)
        {
            var files = await added.FilesAfterAsync(after, sizes.AddedFilesInOnePage, ct).ConfigureAwait(false);
            if (files.Count == 0)
            {
                return null;
            }

            if (await scenes.HandOverPageAsync(run, [.. files.Select(file => file.VideoId)], ct)
                .ConfigureAwait(false) is { } failing)
            {
                var before = failing.Index == 0 ? after : MarkOf(files[failing.Index - 1]);
                var failedRuns = run.FailedRunsAt(failing, after.FailedRemoteId, after.FailedRuns);
                if (!scenes.StepsPast(run, failing, failedRuns))
                {
                    await position.MoveFilesAsync(
                            before with { FailedRuns = failedRuns, FailedRemoteId = failing.Unread }, ct)
                        .ConfigureAwait(false);
                    return AddedFilesLeft.UnreadAnswer;
                }

                after = MarkOf(files[failing.Index]);
                await position.MoveFilesAsync(after, ct).ConfigureAwait(false);
                continue;
            }

            after = MarkOf(files[^1]);
            await position.MoveFilesAsync(after, ct).ConfigureAwait(false);

            if (files.Count < sizes.AddedFilesInOnePage)
            {
                return null;
            }
        }

        return (await added.FilesAfterAsync(after, 1, ct).ConfigureAwait(false)).Count > 0
            ? AddedFilesLeft.MoreFiles
            : null;
    }

    private async Task<AddedFilesLeft?> LinkIdentifiedAsync(
        AddedFilesRun run, LinkAfterScanMark after, int lastRow, CancellationToken ct)
    {
        for (var page = 0; page < PagesInOneRun; page++)
        {
            var rows = await added.IdentifierRowsAfterAsync(after, lastRow, sizes.AddedFilesInOnePage, ct)
                .ConfigureAwait(false);
            if (await scenes.HandOverPageAsync(run, [.. rows.Select(row => (int?)row.VideoId)], ct)
                .ConfigureAwait(false) is { } failing)
            {
                var before = failing.Index == 0 ? after : ReadThrough(after, rows[failing.Index - 1].RowId);
                var failedRuns = run.FailedRunsAt(
                    failing, after.IdentifiedFailedRemoteId, after.IdentifiedFailedRuns);
                if (!scenes.StepsPast(run, failing, failedRuns))
                {
                    await position.MoveIdentifiedAsync(
                            before with
                            {
                                IdentifiedFailedRuns = failedRuns,
                                IdentifiedFailedRemoteId = failing.Unread,
                            },
                            ct)
                        .ConfigureAwait(false);
                    return AddedFilesLeft.UnreadAnswer;
                }

                after = ReadThrough(after, rows[failing.Index].RowId);
                await position.MoveIdentifiedAsync(after, ct).ConfigureAwait(false);
                continue;
            }

            after = ReadThrough(after, rows.Count < sizes.AddedFilesInOnePage ? lastRow : rows[^1].RowId);
            await position.MoveIdentifiedAsync(after, ct).ConfigureAwait(false);

            if (rows.Count < sizes.AddedFilesInOnePage)
            {
                return null;
            }
        }

        return (await added.IdentifierRowsAfterAsync(after, lastRow, 1, ct).ConfigureAwait(false)).Count > 0
            ? AddedFilesLeft.MoreFiles
            : null;
    }

    private static LinkAfterScanMark MarkOf(AddedVideoFile file)
        => new() { AddedAtUtc = file.AddedAtUtc, FileId = file.FileId };

    private static LinkAfterScanMark ReadThrough(LinkAfterScanMark mark, int row)
        => mark with
        {
            IdentifiedAfterRow = row,
            IdentifiedFailedRuns = 0,
            IdentifiedFailedRemoteId = null,
        };
}
