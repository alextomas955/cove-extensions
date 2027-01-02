using System.Diagnostics;
using Cove.Core.Events;
using Renamer.Planner;

using static Renamer.Execution.KindEvents;
using static Renamer.Planner.PathOps;

namespace Renamer.Execution;

// Moves the files of a journal batch back. The target is the recorded path and is never computed again,
// because the metadata may have changed since the rename. The current path comes from Cove's database.
//
// A sidecar that cannot go back is a warning, because the media file and its row are back in place.
public sealed class UndoReplayer
{
    private readonly IRenamerDataPort _port;
    private readonly IEventBus _eventBus;
    private readonly CrossVolumeMover _cross;
    private readonly MovedFileSaver _saver;

    public UndoReplayer(IRenamerDataPort port, IEventBus eventBus, CrossVolumeMover? cross = null)
    {
        _port = port;
        _eventBus = eventBus;
        _cross = cross ?? new CrossVolumeMover();
        _saver = new MovedFileSaver(port, _cross);
    }

    // NewPath is empty when the file is no longer in the library. Stop decides whether the row is deleted or
    // kept for another try. A batch can hold two rows for one file, so RunId and Seq name the row. LogReason is
    // for a reason with more detail than the settings page shows.
    public sealed record UndoFailure(
        string RunId,
        long Seq,
        int FileId,
        string OldPath,
        string NewPath,
        string Reason,
        UndoStopReason Stop,
        string? LogReason = null);

    // The entry was restored, but something beside it was not.
    public sealed record UndoWarning(int FileId, string Detail);

    // Failed: the file moved back but its save failed, so it is at its new path again. Skipped: the file did
    // not move. Restored: the rows whose file is back.
    public sealed record UndoRunResult(
        IReadOnlyList<UndoFailure> Failed,
        IReadOnlyList<UndoFailure> Skipped,
        IReadOnlyList<RevertRow> Restored,
        IReadOnlyList<UndoWarning> Warnings)
    {
        public int Undone => Restored.Count;
    }

    // The rows must come newest first. retireRestored must not follow ct: its file has already moved.
    public async Task<UndoRunResult> RevertAsync(
        RevertBatch batch, Func<RevertRow, Task> retireRestored, CancellationToken ct = default)
    {
        var failed = new List<UndoFailure>();
        var skipped = new List<UndoFailure>();
        var restored = new List<RevertRow>();
        var warnings = new List<UndoWarning>();

        foreach (var entry in batch.Rows)
        {
            ct.ThrowIfCancellationRequested();
            string currentPath = "";
            bool undone = false;

            // On the path that the file goes back to as well, and kept until its row is retired. That takes every
            // newer row of the file with it, so no other rename may move the file on before.
            FileClaim? claim = null;
            try
            {
                try
                {
                    // Read for each file, because copying the one before it can take minutes.
                    if (await LoadFileAsync(batch.Kind, entry, ct) is not { } current)
                    {
                        skipped.Add(new UndoFailure(
                            entry.RunId, entry.Seq, entry.FileId, entry.OldPath, "",
                            "the file is no longer in the library",
                            UndoStopReason.FileNoLongerInLibrary));
                        continue;
                    }

                    currentPath = JoinPath(current.ParentFolderPath, current.Basename);
                    claim = FileClaim.TryTake(currentPath, NormalizeSlash(entry.OldPath));

                    // Read again, because another rename may have saved a new path just before the claim.
                    if (claim is null
                        || await LoadFileAsync(batch.Kind, entry, ct) is not { } claimed
                        || JoinPath(claimed.ParentFolderPath, claimed.Basename) != currentPath)
                    {
                        skipped.Add(new UndoFailure(
                            entry.RunId, entry.Seq, entry.FileId, entry.OldPath, currentPath,
                            FileClaim.Refused, StopFor(MoveOutcome.Locked)));
                        continue;
                    }

                    var outcome = await RevertEntryAsync(batch.Kind, entry, current, currentPath, warnings, ct);
                    switch (outcome)
                    {
                        case RevertOutcome.Undone: undone = true; break;
                        case RevertOutcome.Skipped skip: skipped.Add(skip.Failure); break;
                        case RevertOutcome.Failed fail: failed.Add(fail.Failure); break;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    failed.Add(new UndoFailure(
                        entry.RunId, entry.Seq, entry.FileId, entry.OldPath, currentPath,
                        $"unexpected error: {ex.Message}", UndoStopReason.UnexpectedError));
                }

                // Outside the catch: an error in retireRestored does not mean the file failed to come back.
                if (undone)
                {
                    restored.Add(entry);
                    await retireRestored(entry);
                }
            }
            finally
            {
                claim?.Dispose();
            }
        }

        return new UndoRunResult(failed, skipped, restored, warnings);
    }

    private async Task<RenamerFile?> LoadFileAsync(RenamerFileKind kind, RevertRow entry, CancellationToken ct)
        => (await _port.LoadEntityAsync(kind, entry.EntityId, ct))?.Files
            .FirstOrDefault(f => f.FileId == entry.FileId);

    private async Task<RevertOutcome> RevertEntryAsync(
        RenamerFileKind kind, RevertRow entry, RenamerFile current, string currentPath,
        List<UndoWarning> warnings, CancellationToken ct)
    {
        // Already back, from an earlier undo that stopped before it deleted the row. The compare is exact,
        // because a path that differs only by case still has to move.
        if (string.Equals(currentPath, NormalizeSlash(entry.OldPath), StringComparison.Ordinal))
        {
            return RevertOutcome.UndoneInstance;
        }

        string oldDir = DirOf(entry.OldPath);
        string oldBasename = BasenameOf(entry.OldPath);

        var (skip, oldFolderId) = await PrepareRestoreTargetAsync(entry, currentPath, oldDir, oldBasename, ct);
        if (skip is not null)
        {
            return skip;
        }

        // The media file still comes back when this cannot be read.
        _ = RevertDelta.TryParse(entry.SidecarsJson, out var delta);
        var reverseSidecars = delta.Sidecars
            .Select(s => new SidecarMove(ToNative(CurrentPathOf(s, delta, current)), ToNative(s.FromPath)))
            .ToList();

        bool sameVolume = VolumeClassifier.SameVolume(currentPath, entry.OldPath);

        var move = await Movers.MoveAsync(
            sameVolume, _cross, ToNative(currentPath), ToNative(entry.OldPath), reverseSidecars, ct);
        var movedSidecars = move.MovedSidecars;
        var sidecarWarnings = move.Warnings;

        if (!move.Moved)
        {
            return new RevertOutcome.Skipped(new UndoFailure(
                entry.RunId, entry.Seq, entry.FileId, entry.OldPath, currentPath,
                move.Reason ?? "the file was not moved", StopFor(move.Outcome)));
        }

        foreach (var warning in sidecarWarnings)
        {
            warnings.Add(new UndoWarning(entry.FileId, warning));
        }

        // A caption that did not move back keeps its stored name, or the row would name a file that is not there.
        var movedBackNames = movedSidecars
            .Select(s => BasenameOf(NormalizeSlash(s.To)))
            .ToHashSet(StringComparer.Ordinal);
        var restoredCaptions = delta.Captions
            .Where(c => movedBackNames.Contains(c.OriginalFilename))
            .Select(c => (c.CaptionId, NewFilename: c.OriginalFilename))
            .ToList();

        var mutation = new RenamerFileMutation(
            entry.FileId, oldBasename, oldFolderId, restoredCaptions.Count > 0 ? restoredCaptions : null);
        var failure = await _saver.SaveOrPutBackAsync(
            new CompletedMove(currentPath, entry.OldPath, sameVolume, movedSidecars, current), mutation);
        if (failure is not null)
        {
            var (reason, stop, logReason) = failure switch
            {
                SaveFailure.NotSaved notSaved =>
                    (notSaved.Reason, UndoStopReason.DatabaseSaveFailed, (string?)null),
                SaveFailure.PathMismatch mismatch =>
                    ("Cove stored a different path than expected (see Cove's log)",
                        UndoStopReason.RestoredPathMismatch, DescribeMismatch(entry, mismatch)),
                _ => throw new UnreachableException(),
            };
            return new RevertOutcome.Failed(new UndoFailure(
                entry.RunId, entry.Seq, entry.FileId, entry.OldPath, currentPath, reason, stop, logReason));
        }

        // The save is committed, so a failure here does not make the file any less restored.
        try
        {
            _eventBus.Publish(
                new EntityEvent(EventTypeFor(kind), EntityTypeName(kind), entry.EntityId, RestoredByUndo));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            warnings.Add(new UndoWarning(entry.FileId, $"Cove was not told that the file moved: {ex.Message}"));
        }

        return RevertOutcome.UndoneInstance;
    }

    // Another rename may have moved the caption since, together with its video. Its row then has the new name. A
    // sidecar without a row is only known by the recorded path.
    private static string CurrentPathOf(RevertSidecarDelta sidecar, RevertDelta delta, RenamerFile video)
    {
        var recorded = delta.Captions.FirstOrDefault(c => c.OriginalFilename == BasenameOf(sidecar.FromPath));
        var caption = video.Captions?.FirstOrDefault(c => c.CaptionId == recorded?.CaptionId);
        return caption is not null && File.Exists(ToNative(JoinPath(video.ParentFolderPath, caption.Filename)))
            ? JoinPath(video.ParentFolderPath, caption.Filename)
            : sidecar.ToPath;
    }

    private static string DescribeMismatch(RevertRow entry, SaveFailure.PathMismatch mismatch)
    {
        string what = $"recomputed Path '{mismatch.Recomputed}' != restored path '{NormalizeSlash(entry.OldPath)}'";
        if (!mismatch.FileReturned)
        {
            return $"{what}; the file did not return to the renamed path, so the committed row is left "
                + $"as the save wrote it{mismatch.RollbackNote}";
        }

        return mismatch.RowError is null
            ? $"{what}; rolled back{mismatch.RollbackNote}"
            : $"{what}; file rolled back, database row NOT confirmed at the renamed path: "
              + $"{mismatch.RowError}{mismatch.RollbackNote}";
    }

    private async Task<(RevertOutcome.Skipped? Skip, int OldFolderId)> PrepareRestoreTargetAsync(
        RevertRow entry, string currentPath, string oldDir, string oldBasename,
        CancellationToken ct)
    {
        // Never created again: the drive may only be disconnected, and the file would land on the wrong one.
        if (!Directory.Exists(ToNative(oldDir)))
        {
            return (new RevertOutcome.Skipped(new UndoFailure(
                entry.RunId, entry.Seq, entry.FileId, entry.OldPath, currentPath,
                "the old folder is gone or its drive is not connected",
                UndoStopReason.OriginalDirectoryUnavailable)), 0);
        }

        // The file itself does not count, for a name that differs only by case.
        bool takenOnDisk = File.Exists(ToNative(entry.OldPath)) && !PathsEqual(entry.OldPath, currentPath);
        // Asked second, so that a skipped file adds no folder row.
        int oldFolderId = takenOnDisk ? 0 : await _port.GetOrCreateFolderIdAsync(oldDir, ct);
        if (takenOnDisk || await _port.CollisionExistsAsync(oldFolderId, oldBasename, entry.FileId, ct))
        {
            return (new RevertOutcome.Skipped(new UndoFailure(
                entry.RunId, entry.Seq, entry.FileId, entry.OldPath, currentPath,
                "another file has the old name now",
                UndoStopReason.OriginalLocationOccupied)), 0);
        }

        return (null, oldFolderId);
    }

    // Moved never reaches this. It maps to a reason that keeps the row, so a mistake here cannot delete one.
    private static UndoStopReason StopFor(MoveOutcome outcome) => outcome switch
    {
        MoveOutcome.Locked => UndoStopReason.ReverseMoveLockedOrTargetExists,
        MoveOutcome.TargetExists => UndoStopReason.ReverseMoveLockedOrTargetExists,
        MoveOutcome.PermissionDenied => UndoStopReason.ReverseMovePermissionDenied,
        MoveOutcome.VerifyFailed => UndoStopReason.ReverseMoveVerifyFailed,
        MoveOutcome.Cancelled => UndoStopReason.ReverseMoveCancelled,
        MoveOutcome.Moved => UndoStopReason.UnexpectedError,
    };

    private abstract record RevertOutcome
    {
        public static readonly Undone UndoneInstance = new();
        public sealed record Undone : RevertOutcome;
        public sealed record Skipped(UndoFailure Failure) : RevertOutcome;
        public sealed record Failed(UndoFailure Failure) : RevertOutcome;
    }
}
