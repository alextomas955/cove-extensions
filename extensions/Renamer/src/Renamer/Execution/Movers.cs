using System.Collections.Concurrent;
using Renamer.Planner;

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
    // The files that are moving now. A rename job, an auto-rename and an undo can run at once, and a copy to
    // another drive takes minutes. Without this, two of them would each copy the file under a name of its own.
    private static readonly ConcurrentDictionary<string, byte> MovingSources = new(PathOps.PathComparer);

    public static async Task<MoveResult> MoveAsync(
        bool sameVolume, CrossVolumeMover cross, string from, string to,
        IReadOnlyList<SidecarMove> sidecars, CancellationToken ct)
    {
        if (!MovingSources.TryAdd(from, 0))
        {
            return new MoveResult(
                false, MoveOutcome.Locked, [], [], "the file is in use: another rename is moving it");
        }

        try
        {
            return sameVolume
                ? await DiskMover.MoveAsync(cross, from, to, sidecars, ct)
                : await cross.MoveAsync(from, to, sidecars, ct);
        }
        finally
        {
            MovingSources.TryRemove(from, out _);
        }
    }

    public static async Task<IReadOnlyList<string>> RollbackAsync(
        bool sameVolume, CrossVolumeMover cross, string oldFull, string newFull,
        IReadOnlyList<SidecarMove> movedSidecars)
        => sameVolume
            ? await DiskMover.RollbackAsync(cross, oldFull, newFull, movedSidecars)
            : await cross.RollbackAsync(oldFull, newFull, movedSidecars);

    private static readonly Lock[] MoveGates = [.. Enumerable.Range(0, 64).Select(_ => new Lock())];

    // The error numbers of Linux and macOS, which .NET puts in the HResult of the exception.
    private const int NotPermitted = 1;
    private const int AccessDenied = 13;
    private const int OtherDevice = 18;

    // Throws an IOException when the target exists. On Unix the move tests the target and then renames over it,
    // so two moves to one name at the same moment can lose a file. Every move goes through here, and moves to
    // the same name wait for each other. A file that another program creates in that moment is not protected.
    //
    // On Unix File.Move links or copies a file that it cannot rename, and leaves that behind when it may not
    // delete the source. Directory.Move takes a file too and only renames. It refuses a change of case alone,
    // which File.Move renames.
    //
    // Not one lock for all moves, because on Windows File.Move copies the whole file when it cannot rename.
    public static void MoveNoClobber(string from, string to)
    {
        uint hash = (uint)StringComparer.OrdinalIgnoreCase.GetHashCode(Path.GetFileName(to));
        lock (MoveGates[hash % MoveGates.Length])
        {
            if (OperatingSystem.IsWindows() || PathOps.PathsEqual(from, to))
            {
                File.Move(from, to);
                return;
            }

            try
            {
                Directory.Move(from, to);
            }
            catch (IOException ex) when (ex.HResult is NotPermitted or AccessDenied)
            {
                throw new UnauthorizedAccessException(ex.Message, ex);
            }
        }
    }

    // A linked folder or a pooled drive can lead to another device under the same mount point, so only the
    // refused rename tells.
    public static bool IsOnAnotherDevice(IOException ex) =>
        !OperatingSystem.IsWindows() && ex.HResult == OtherDevice;

    public static void EnsureParentDir(string fullPath)
    {
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }
}
