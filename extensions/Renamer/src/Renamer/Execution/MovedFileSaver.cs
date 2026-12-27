using Renamer.Planner;

using static Renamer.Planner.PathOps;

namespace Renamer.Execution;

// A disk move that succeeded, with its paths in forward-slash form. MovedSidecars holds only the pairs
// that moved. Before is the file as it was loaded, or null when it was not.
internal sealed record CompletedMove(
    string From, string To, bool SameVolume, IReadOnlyList<SidecarMove> MovedSidecars, RenamerFile? Before);

// Why a moved file does not stand at its new path.
internal abstract record SaveFailure
{
    // The save threw, so the database still names the old path.
    public sealed record NotSaved(string Reason) : SaveFailure;

    // The save committed a path the file was not moved to. When FileReturned is false the row is left as
    // the save wrote it. RowError says why a row written back could not be confirmed. RollbackNote is
    // empty after a clean rollback.
    public sealed record PathMismatch(string Recomputed, bool FileReturned, string? RowError, string RollbackNote)
        : SaveFailure;
}

// Saves the row of a file that has already moved, or puts the file back so that disk and database agree.
// A rename and an undo both go through here. Only the save follows the caller's token: from then on the
// work has to finish, or the file and its row name different places.
internal sealed class MovedFileSaver(IRenamerDataPort port, CrossVolumeMover cross)
{
    // Returns null when the row is saved and names the path the file is at. A cancelled save is rethrown
    // after the file is back.
    public async Task<SaveFailure?> SaveOrPutBackAsync(
        CompletedMove move, RenamerFileMutation mutation, CancellationToken ct)
    {
        string recomputed;
        try
        {
            recomputed = await port.ApplyAndSaveAsync(mutation, ct);
        }
        catch (Exception ex)
        {
            IReadOnlyList<string> warnings = await RollBackAsync(move);
            if (ex is OperationCanceledException)
            {
                throw;
            }

            // A rollback reports what it could not restore only in its warnings.
            return new SaveFailure.NotSaved(warnings.Count > 0
                ? $"DB save failed; rollback INCOMPLETE: {ex.Message}; rollback warnings: {string.Join("; ", warnings)}"
                : $"DB save failed; file rolled back: {ex.Message}");
        }

        return PathsEqual(recomputed, move.To) ? null : await UndoSaveAsync(move, mutation, recomputed);
    }

    private Task<IReadOnlyList<string>> RollBackAsync(CompletedMove move)
        => Movers.RollbackAsync(
            move.SameVolume, cross, ToNative(move.From), ToNative(move.To), move.MovedSidecars);

    private async Task<SaveFailure> UndoSaveAsync(CompletedMove move, RenamerFileMutation saved, string recomputed)
    {
        IReadOnlyList<string> warnings = await RollBackAsync(move);
        string rollbackNote = warnings.Count > 0 ? $"; rollback warnings: {string.Join("; ", warnings)}" : "";

        // Whether the row may be put back is read off the media file's own location. The warnings also
        // cover the sidecars, so a caption that could not come back would stop the row returning to the
        // file it names. A case-only move is its own target where the volume ignores case, so its target
        // is never vacated.
        bool fileReturned = File.Exists(ToNative(move.From))
            && (PathsEqual(move.To, move.From) || !File.Exists(ToNative(move.To)));

        return new SaveFailure.PathMismatch(
            recomputed, fileReturned, fileReturned ? await RestoreRowAsync(move, saved) : null, rollbackNote);
    }

    // Writes back what the save changed: the basename, the folder when the save set one, and only the
    // caption filenames it rewrote. Returns null once the row names the path the file is back at.
    private async Task<string?> RestoreRowAsync(CompletedMove move, RenamerFileMutation saved)
    {
        if (move.Before is not { } before)
        {
            return "the file's pre-rename row was not loaded";
        }

        var captions = (before.Captions ?? [])
            .Where(c => saved.CaptionRenames?.Any(r => r.CaptionId == c.CaptionId) == true)
            .Select(c => (c.CaptionId, NewFilename: c.Filename))
            .ToList();

        string recomputed;
        try
        {
            recomputed = await port.ApplyAndSaveAsync(
                new RenamerFileMutation(
                    saved.FileId, before.Basename,
                    saved.NewParentFolderId is null ? null : before.ParentFolderId,
                    captions.Count > 0 ? captions : null),
                CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ex.Message;
        }

        return PathsEqual(recomputed, move.From)
            ? null
            : $"it recomputed to '{recomputed}', not '{NormalizeSlash(move.From)}'";
    }
}
