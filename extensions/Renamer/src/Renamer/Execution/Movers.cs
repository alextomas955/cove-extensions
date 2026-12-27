namespace Renamer.Execution;

// One planned sidecar move, absolute on both sides. Either separator is accepted.
public readonly record struct SidecarMove(string From, string To);

// The outcome of a move by either tier. MovedSidecars holds the pairs that actually moved, in move
// order, which is what a rollback reverses. Reason is null on success. A move that did not happen is a
// skip and never a thrown error.
public sealed record MoveResult(
    bool Moved,
    MoveOutcome Outcome,
    IReadOnlyList<SidecarMove> MovedSidecars,
    IReadOnlyList<string> Warnings,
    string? Reason);

// Picks the tier for a move. A rollback goes back through the tier that moved the file.
internal static class Movers
{
    public static async Task<MoveResult> MoveAsync(
        bool sameVolume, CrossVolumeMover cross, string from, string to,
        IReadOnlyList<SidecarMove> sidecars, CancellationToken ct)
        => sameVolume
            ? DiskMover.Move(from, to, sidecars)
            : await cross.MoveAsync(from, to, sidecars, ct);

    public static async Task<IReadOnlyList<string>> RollbackAsync(
        bool sameVolume, CrossVolumeMover cross, string oldFull, string newFull,
        IReadOnlyList<SidecarMove> movedSidecars, CancellationToken ct)
        => sameVolume
            ? DiskMover.Rollback(oldFull, newFull, movedSidecars)
            : await cross.RollbackAsync(oldFull, newFull, movedSidecars, ct);

    private static readonly Lock[] MoveGates = [.. Enumerable.Range(0, 64).Select(_ => new Lock())];

    // Moves a file and throws an IOException when the destination exists. On Unix File.Move tests the
    // destination and then calls rename, which replaces a file that took the name in between. Two
    // renames running at once can meet in that window and one of the files is lost, so every move this
    // extension makes goes through here, and moves to one filename take turns. A file another program
    // creates in the window is not covered.
    //
    // The gate is picked by filename without case, so two spellings of one destination share it.
    // Moves to other names mostly run in parallel, because File.Move copies the whole file when the
    // system cannot rename across the two folders.
    public static void MoveNoClobber(string from, string to)
    {
        uint hash = (uint)StringComparer.OrdinalIgnoreCase.GetHashCode(Path.GetFileName(to));
        lock (MoveGates[hash % MoveGates.Length])
        {
            File.Move(from, to);
        }
    }

    public static void EnsureParentDir(string fullPath)
    {
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }
}
