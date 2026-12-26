using WhisparrSync.Options;

namespace WhisparrSync.Linking;

/// <summary>How far the linking of new files has come, as it is stored.</summary>
/// <remarks>
/// A save that turned the setting off while a run went is not undone: a position moves only where one is
/// stored. A move to the same place keeps its new count of failed runs, so each failing run can record it.
/// </remarks>
internal sealed class AddedFilesPosition(OptionsWriter options)
{
    // Null where the setting is off.
    internal async Task<LinkAfterScanMark?> ReadAsync(CancellationToken ct)
        => (await options.LoadAsync(ct).ConfigureAwait(false)).LinkAfterScan;

    // Before the first run the file position is still the moment the setting was turned on.
    internal Task StartIdentifiedAtAsync(int lastRow, CancellationToken ct)
        => options.MutateAsync(
            stored => stored.LinkAfterScan is { IdentifiedAfterRow: null } mark
                ? stored with
                {
                    LinkAfterScan = mark with { IdentifiedAfterRow = lastRow, SinceUtc = mark.AddedAtUtc },
                }
                : stored,
            ct);

    internal Task MoveFilesAsync(LinkAfterScanMark reached, CancellationToken ct)
        => options.MutateAsync(
            stored => stored.LinkAfterScan is { } mark
                && (mark.AddedAtUtc, mark.FileId).CompareTo((reached.AddedAtUtc, reached.FileId)) <= 0
                ? stored with
                {
                    LinkAfterScan = mark with
                    {
                        AddedAtUtc = reached.AddedAtUtc,
                        FileId = reached.FileId,
                        FailedRuns = reached.FailedRuns,
                        FailedRemoteId = reached.FailedRemoteId,
                    },
                }
                : stored,
            ct);

    // A setting turned off and on again while the run went has no row, and keeps none.
    internal Task MoveIdentifiedAsync(LinkAfterScanMark reached, CancellationToken ct)
        => options.MutateAsync(
            stored => stored.LinkAfterScan is { } mark
                && mark.IdentifiedAfterRow <= reached.IdentifiedAfterRow
                ? stored with
                {
                    LinkAfterScan = mark with
                    {
                        IdentifiedAfterRow = reached.IdentifiedAfterRow,
                        IdentifiedFailedRuns = reached.IdentifiedFailedRuns,
                        IdentifiedFailedRemoteId = reached.IdentifiedFailedRemoteId,
                    },
                }
                : stored,
            ct);
}
