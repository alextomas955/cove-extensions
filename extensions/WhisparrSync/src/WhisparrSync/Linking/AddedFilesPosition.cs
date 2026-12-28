using WhisparrSync.Connection;
using WhisparrSync.Options;

namespace WhisparrSync.Linking;

/// <summary>
/// A position moves only where one is stored, so a save that turned the setting off during a run is
/// not undone. A move to the same place keeps its new count of failed runs.
/// </summary>
internal sealed class AddedFilesPosition(OptionsWriter options)
{
    // Null where the setting is off.
    internal async Task<LinkAfterScanMark?> ReadAsync(CancellationToken ct)
        => (await options.LoadAsync(ct).ConfigureAwait(false)).LinkAfterScan;

    internal Task StartIdentifiedAtAsync(int lastRow, CancellationToken ct)
        => MoveAsync(
            mark => mark.Identified is null
                ? mark with { Identified = new IdentifierCursor { RowId = lastRow } }
                : mark,
            ct);

    internal Task MoveFilesAsync(AddedFileCursor reached, CancellationToken ct)
        => MoveAsync(
            mark => (mark.Files.AddedAtUtc, mark.Files.FileId).CompareTo((reached.AddedAtUtc, reached.FileId)) <= 0
                ? mark with { Files = reached }
                : mark,
            ct);

    // A setting turned off and on again during the run has no row, and keeps none.
    internal Task MoveIdentifiedAsync(IdentifierCursor reached, CancellationToken ct)
        => MoveAsync(
            mark => mark.Identified?.RowId <= reached.RowId ? mark with { Identified = reached } : mark, ct);

    private Task<WhisparrSyncOptions> MoveAsync(Func<LinkAfterScanMark, LinkAfterScanMark> move, CancellationToken ct)
        => options.MutateAsync(
            stored => stored.LinkAfterScan is { } mark ? stored with { LinkAfterScan = move(mark) } : stored, ct);
}
