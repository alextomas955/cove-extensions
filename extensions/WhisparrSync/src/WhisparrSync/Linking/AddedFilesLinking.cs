using WhisparrSync.Options;
using WhisparrSync.Whisparr;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Linking;

internal enum AddedFilesLeft
{
    /// <summary>The run read as many pages as one run reads.</summary>
    MoreFiles,

    /// <summary>The run stopped at a scene whose answer could not be read.</summary>
    UnreadAnswer,
}

/// <summary>Links the scenes whose files Cove added, and then the scenes Cove identified
/// since.</summary>
/// <remarks>
/// The second pass is for a file an earlier run passed while its scene had no identifier. The
/// position moves after each page Whisparr answered for in full. A scene whose answer could not be
/// read stops the run just before it, and the next run tries it again.
/// </remarks>
internal sealed class AddedFilesLinking(
    AddedFilesReader added,
    AddedFilesPosition position,
    LinkAiming aiming,
    AddedFilesHandOver scenes,
    AddedFilesLinkState state,
    LinkingSizes sizes,
    TimeProvider clock)
{
    // So a scan that added a large share of the library leaves the rest to later runs.
    internal const int PagesInOneRun = 10;

    // Longer than Cove takes to save one scene. Two saves at once can commit their rows out of
    // number order, so a lower row can still be on its way when the last one is read.
    private static readonly TimeSpan IdentifierSaveAllowance = TimeSpan.FromSeconds(2);

    // A row added after the start is left to the run that its own update starts. The first run only
    // records the last row, because its pass over the files reaches every file added since the
    // setting was turned on.
    internal async Task<(LinkRun Run, AddedFilesLeft? Left)> RunAsync(
        LinkTarget target,
        LinkAfterScanMark after,
        AddDefaults? adding,
        bool afterScan,
        IJobProgress progress,
        CancellationToken ct)
    {
        try
        {
            var lastRow = await added.LastIdentifierRowAsync(ct).ConfigureAwait(false);
            state.ReadsThrough = lastRow;
            if (after.Identified is null)
            {
                await position.StartIdentifiedAtAsync(lastRow, ct).ConfigureAwait(false);
            }

            AddedFilesLeft? left = null;
            var run = await aiming.RunAsync(
                    target,
                    async pass => left = await LinkEachAsync(
                            new AddedFilesRun(pass with { Progress = progress, Adding = adding }, afterScan),
                            after,
                            lastRow,
                            ct)
                        .ConfigureAwait(false),
                    ct)
                .ConfigureAwait(false);
            return (run, left);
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

    // end is the position after the last page, null for that of its last entry.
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
            if (await AsSetNowAsync(run, ct).ConfigureAwait(false) is not { } runNow)
            {
                return null;
            }

            run = runNow;
            var entries = await readAfter(after, sizes.AddedFilesInOnePage).ConfigureAwait(false);
            var isLastPage = entries.Count < sizes.AddedFilesInOnePage;
            if (await scenes.HandOverPageAsync(run, [.. entries.Select(entry => entry.VideoId)], ct)
                .ConfigureAwait(false) is { } failing)
            {
                var stopped = run.StoppedAt(failing.Unread, failed);
                if (!scenes.StepsPast(run, failing, stopped.Runs))
                {
                    await moveTo(Before(entries, failing.Index) ?? after, stopped).ConfigureAwait(false);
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

    // The user can change the setting during the run. Null where it is off now.
    private async Task<AddedFilesRun?> AsSetNowAsync(AddedFilesRun run, CancellationToken ct)
        => await position.ReadAsync(ct).ConfigureAwait(false) switch
        {
            null => null,
            { AddsMissing: true } => run,
            _ => run with { Pass = run.Pass with { Adding = null } },
        };

    // Null for the first entry of a page.
    private static TCursor? Before<TCursor>(IReadOnlyList<AddedEntry<TCursor>> entries, int index)
        where TCursor : class
        => index == 0 ? null : entries[index - 1].At;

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
