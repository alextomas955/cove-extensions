namespace Renamer.Execution;

public readonly record struct SidecarMove(string From, string To);

// MovedSidecars holds the pairs that really moved, in order, which is what a rollback reverses. Reason is
// null on success.
public sealed record MoveResult(
    bool Moved,
    MoveOutcome Outcome,
    IReadOnlyList<SidecarMove> MovedSidecars,
    IReadOnlyList<string> Warnings,
    string? Reason);

// A rollback must use the same class that moved the file.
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
        IReadOnlyList<SidecarMove> movedSidecars)
        => sameVolume
            ? DiskMover.Rollback(oldFull, newFull, movedSidecars)
            : await cross.RollbackAsync(oldFull, newFull, movedSidecars);

    private static readonly Lock[] MoveGates = [.. Enumerable.Range(0, 64).Select(_ => new Lock())];

    // Throws an IOException when the target exists. On Unix File.Move tests the target and then renames over it,
    // so two moves to one name at the same moment can lose a file. Every move goes through here, and moves to
    // the same name wait for each other. A file that another program creates in that moment is not protected.
    //
    // Not one lock for all moves, because File.Move copies the whole file when it cannot rename.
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
