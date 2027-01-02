using Renamer.Planner;

using static Renamer.Planner.PathOps;

namespace Renamer.Execution;

// A finished disk move, with forward slashes. MovedSidecars holds only the pairs that moved. Before is the
// file as it was loaded, or null when it was not.
internal sealed record CompletedMove(
    string From, string To, bool SameVolume, IReadOnlyList<SidecarMove> MovedSidecars, RenamerFile? Before);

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

// Saves the row of a file that has already moved, or puts the file back. Nothing here can be cancelled: Cove runs
// more queries after its commit, and a cancel there would put the file back while its row keeps the new name.
internal sealed class MovedFileSaver(IRenamerDataPort port, CrossVolumeMover cross)
{
    // Null when the row names the path the file is at.
    public async Task<SaveFailure?> SaveOrPutBackAsync(CompletedMove move, RenamerFileMutation mutation)
    {
        mutation = mutation with
        {
            MovedSidecars = [.. move.MovedSidecars.Select(s => (Path.GetFileName(s.From), Path.GetFileName(s.To)))],
        };
        string recomputed;
        try
        {
            recomputed = await port.ApplyAndSaveAsync(mutation, CancellationToken.None);
        }
#pragma warning disable CA1031 // Whatever stopped the save, the file has to go back.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            IReadOnlyList<string> warnings = await RollBackAsync(move);
            return new SaveFailure.NotSaved(warnings.Count > 0
                ? $"Cove could not save the change ({ex.Message}), and putting the files back did not fully work: "
                    + string.Join("; ", warnings)
                : $"Cove could not save the change ({ex.Message}), so the file is where it was before");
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

        // Decided by where the media file is and not by the warnings, which also cover the sidecars. A move that
        // changes only case never leaves its target empty.
        bool fileReturned = File.Exists(ToNative(move.From))
            && (PathsEqual(move.To, move.From) || !File.Exists(ToNative(move.To)));

        return new SaveFailure.PathMismatch(
            recomputed, fileReturned, fileReturned ? await RestoreRowAsync(move, saved) : null, rollbackNote);
    }

    // Writes back only what the save changed. Null once the row names the path the file is back at.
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
                    captions.Count > 0 ? captions : null,
                    MovedSidecars: [.. saved.MovedSidecars!.Select(s => (s.NewName, s.OldName))]),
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
