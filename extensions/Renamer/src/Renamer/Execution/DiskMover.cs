using static Renamer.Planner.PathOps;

namespace Renamer.Execution;

// Moves within one volume. A move that turns out to reach another one goes to CrossVolumeMover. Never throws for
// an IO or permission error and never overwrites a file.
public static class DiskMover
{
    // When the primary file does not move, no sidecar is touched.
    public static async Task<MoveResult> MoveAsync(
        CrossVolumeMover cross, string oldFull, string newFull, IReadOnlyList<SidecarMove> sidecars,
        CancellationToken ct)
    {
        try
        {
            Movers.EnsureParentDir(newFull);
            Movers.MoveNoClobber(oldFull, newFull);
        }
        catch (IOException ex) when (Movers.IsOnAnotherDevice(ex))
        {
            return await cross.MoveAsync(oldFull, newFull, sidecars, ct);
        }
        catch (IOException ex)
        {
            // A taken target and a locked source raise the same exception.
            return File.Exists(newFull)
                ? new MoveResult(false, MoveOutcome.TargetExists, [], [],
                    $"another file already has the name and was not overwritten: {ex.Message}")
                : new MoveResult(false, MoveOutcome.Locked, [], [], $"the file could not be moved: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            return new MoveResult(false, MoveOutcome.PermissionDenied, [], [], $"permission denied: {ex.Message}");
        }

        var moved = new List<SidecarMove>();
        var warnings = new List<string>();
        foreach (var sc in sidecars)
        {
            await MoveSidecarAsync(cross, sc, moved, warnings, ct);
        }

        return new MoveResult(true, MoveOutcome.Moved, moved, warnings, null);
    }

    private static async Task MoveSidecarAsync(
        CrossVolumeMover cross, SidecarMove sc, List<SidecarMove> moved, List<string> warnings, CancellationToken ct)
    {
        if (IsTakenByAnotherFile(sc.From, sc.To))
        {
            warnings.Add($"the sidecar file stayed behind, because {sc.To} already exists");
            return;
        }

        try
        {
            Movers.EnsureParentDir(sc.To);
            Movers.MoveNoClobber(sc.From, sc.To);
            moved.Add(sc);
        }
        catch (IOException ex) when (Movers.IsOnAnotherDevice(ex))
        {
            await cross.MoveSidecarAsync(sc, moved, warnings, ct);
        }
        catch (IOException ex)
        {
            warnings.Add($"the sidecar file {sc.From} could not be moved to {sc.To} and stayed behind, because it is "
                + $"in use or the name is taken: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            warnings.Add($"the sidecar file {sc.From} could not be moved to {sc.To} and stayed behind, because Cove "
                + $"has no permission: {ex.Message}");
        }
    }

    // Never throws; the warnings say what could not be restored.
    public static async Task<IReadOnlyList<string>> RollbackAsync(
        CrossVolumeMover cross, string oldFull, string newFull, IReadOnlyList<SidecarMove> movedSidecars)
    {
        var warnings = new List<string>();

        for (int i = movedSidecars.Count - 1; i >= 0; i--)
        {
            var sc = movedSidecars[i];
            await SafeMoveBackAsync(cross, sc.To, sc.From, warnings);
        }

        await SafeMoveBackAsync(cross, newFull, oldFull, warnings);
        return warnings;
    }

    private static async Task SafeMoveBackAsync(
        CrossVolumeMover cross, string from, string to, List<string> warnings)
    {
        try
        {
            if (!File.Exists(from))
            {
                warnings.Add($"{from} could not be put back, because it is not there any more");
                return;
            }
            if (IsTakenByAnotherFile(from, to))
            {
                warnings.Add($"{from} could not be put back, because another file is at {to} now");
                return;
            }
            Movers.EnsureParentDir(to);
            Movers.MoveNoClobber(from, to);
        }
        catch (IOException ex) when (Movers.IsOnAnotherDevice(ex))
        {
            await cross.SafeCopyBackAsync(from, to, warnings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warnings.Add($"{from} could not be moved back to {to}: {ex.Message}");
        }
    }

    // Where case does not matter, a move that changes only case finds its own file at the target.
    private static bool IsTakenByAnotherFile(string from, string to) => File.Exists(to) && !PathsEqual(from, to);
}
