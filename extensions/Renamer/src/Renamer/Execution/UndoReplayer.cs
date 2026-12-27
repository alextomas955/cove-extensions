using System.Diagnostics;
using Cove.Core.Events;
using Renamer.Planner;

using static Renamer.Execution.KindEvents;
using static Renamer.Planner.PathOps;

namespace Renamer.Execution;

// Reverse-replays a journalled renamer batch to restore files to their original locations. The undo
// is driven by the paths recorded on each row: the metadata that produced the original name may have
// changed since, so a recomputed name is not a safe restore target.
//
// The file's current path comes from Cove's database. The forward executor appends a journal row only
// after asserting the recomputed database path equals the location it just moved to, and the one
// branch that lets disk and database diverge writes no row, so the database path is exact.
//
// Each entry runs the forward executor's safety order in reverse: re-check the old slot is free on
// both disk and database, move on disk, then save. A save that throws rolls the disk move back, and a
// save that commits to a path the file is not at rolls the disk back and writes the row back with it,
// so there is no state where disk and database disagree. Entries are independent; one failure does not
// abort the batch.
//
// Sidecars replay the delta the forward path recorded, reversed; see RevertDelta. A sidecar that
// cannot go back leaves the entry restored with a warning, since the media file and its row are both
// at the original location. A caption's stored filename is written back only when its file moved back.
//
// Each restored row is handed to the caller's retirement as soon as its file is back, so a run that
// stops part way leaves pending only the rows it did not reach.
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

    // One failed or skipped reverse-replay entry. NewPath is empty when the file is no longer in the
    // library. Stop is what decides whether the row is retired as unrestorable or left pending.
    //
    // RunId and Seq carry the row's identity: a batch can hold two rows for one file id, so a caller
    // retiring this exact row cannot reconstruct it from the file id or the paths.
    public sealed record UndoFailure(
        string RunId,
        long Seq,
        int FileId,
        string OldPath,
        string NewPath,
        string Reason,
        UndoStopReason Stop);

    // A non-fatal note about an entry that was restored anyway.
    public sealed record UndoWarning(int FileId, string Detail);

    // Failed holds entries whose reverse move succeeded but whose save either threw or committed
    // without a row the restored path could be verified against. Both roll the disk back to the
    // renamed location, and a save that committed has its row written back to that location too, so
    // long as the media file got there. Skipped holds entries whose old slot was occupied or locked,
    // which are never clobbered. Restored names the rows whose file is back.
    //
    // Warnings is separate from the two problem buckets: those entries succeeded.
    public sealed record UndoRunResult(
        IReadOnlyList<UndoFailure> Failed,
        IReadOnlyList<UndoFailure> Skipped,
        IReadOnlyList<RevertRow> Restored,
        IReadOnlyList<UndoWarning> Warnings)
    {
        public int Undone => Restored.Count;
    }

    // The batch arrives newest-first from the journal, which is the order the rows must be replayed in.
    //
    // retireRestored must not follow ct: the file it is called for has already moved.
    public async Task<UndoRunResult> RevertAsync(
        RevertBatch batch, Func<RevertRow, Task> retireRestored, CancellationToken ct = default)
    {
        var failed = new List<UndoFailure>();
        var skipped = new List<UndoFailure>();
        var restored = new List<RevertRow>();
        var warnings = new List<UndoWarning>();

        // Every file of a loaded entity, so a multi-file item costs one query. The whole row is kept, not
        // just its path: a save that commits to the wrong path is put back from the folder id and caption
        // filenames recorded here, which no longer exist once the save has overwritten them. An entry is
        // used once, because a second row for the same file has to start from where the first one left it.
        var currentFiles = new Dictionary<int, RenamerFile>();

        foreach (var entry in batch.Rows)
        {
            ct.ThrowIfCancellationRequested();
            string currentPath = "";
            bool undone = false;
            try
            {
                if (!currentFiles.ContainsKey(entry.FileId)
                    && await _port.LoadEntityAsync(batch.Kind, entry.EntityId, ct) is { } entity)
                {
                    foreach (var file in entity.Files)
                    {
                        currentFiles[file.FileId] = file;
                    }
                }

                if (!currentFiles.Remove(entry.FileId, out var current))
                {
                    // The row outlived its file, deleted since the rename: nothing to move back, and no
                    // current path to name.
                    skipped.Add(new UndoFailure(
                        entry.RunId, entry.Seq, entry.FileId, entry.OldPath, "",
                        "skipped: the renamed file is no longer in the library",
                        UndoStopReason.FileNoLongerInLibrary));
                    continue;
                }

                currentPath = JoinPath(current.ParentFolderPath, current.Basename);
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
                // Host shutdown is cancellation, not a per-entry failure, so the filter excludes it. Any
                // other throw fails only this entry; the batch continues.
                failed.Add(new UndoFailure(
                    entry.RunId, entry.Seq, entry.FileId, entry.OldPath, currentPath,
                    $"unexpected error: {ex.Message}", UndoStopReason.UnexpectedError));
            }

            // Outside the catch: a retirement that throws is not a file that failed to come back.
            if (undone)
            {
                restored.Add(entry);
                await retireRestored(entry);
            }
        }

        return new UndoRunResult(failed, skipped, restored, warnings);
    }

    private async Task<RevertOutcome> RevertEntryAsync(
        RenamerFileKind kind, RevertRow entry, RenamerFile current, string currentPath,
        List<UndoWarning> warnings, CancellationToken ct)
    {
        // An earlier undo that stopped before it retired the row. A path that differs only by case still
        // has to move, so the comparison is exact.
        if (string.Equals(currentPath, NormalizeSlash(entry.OldPath), StringComparison.Ordinal))
        {
            return RevertOutcome.UndoneInstance;
        }

        // A rejected restore target is a reported skip that never reaches a folder-row create or a disk
        // write.
        string oldDir = DirOf(entry.OldPath);
        string oldBasename = BasenameOf(entry.OldPath);

        var (skip, oldFolderId) = await PrepareRestoreTargetAsync(entry, currentPath, oldDir, oldBasename, ct);
        if (skip is not null)
        {
            return skip;
        }

        // The recorded delta, reversed: every sidecar the forward move actually made, replayed from its
        // destination back to its source. An unreadable delta yields an empty one, so the media file
        // this row names still comes back.
        _ = RevertDelta.TryParse(entry.SidecarsJson, out var delta);
        var reverseSidecars = delta.Sidecars
            .Select(s => new SidecarMove(ToNative(s.ToPath), ToNative(s.FromPath)))
            .ToList();

        // A non-moved result, whether locked, target-exists, verify-failed, disk-full or offline, is a
        // reported skip and never a clobber.
        bool sameVolume = VolumeClassifier.SameVolume(currentPath, entry.OldPath);

        // The moved sidecars are the ones that actually came back: a rollback reverses exactly those, and
        // they decide which caption filenames may be written back.
        var move = await Movers.MoveAsync(
            sameVolume, _cross, ToNative(currentPath), ToNative(entry.OldPath), reverseSidecars, ct);
        var movedSidecars = move.MovedSidecars;
        var sidecarWarnings = move.Warnings;

        if (!move.Moved)
        {
            return new RevertOutcome.Skipped(new UndoFailure(
                entry.RunId, entry.Seq, entry.FileId, entry.OldPath, currentPath,
                move.Reason ?? "skipped: reverse move did not happen", StopFor(move.Outcome)));
        }

        // A sidecar that could not go back, because its old slot is occupied or it is locked, is a
        // warning and not a failure. The media file is at its original path and its row is about to
        // agree.
        foreach (var warning in sidecarWarnings)
        {
            warnings.Add(new UndoWarning(entry.FileId, warning));
        }

        // Only a caption whose file actually moved back gets its stored filename written back. Writing
        // back a caption still sitting at its renamed name would leave the database naming a file that
        // does not exist.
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
            new CompletedMove(currentPath, entry.OldPath, sameVolume, movedSidecars, current), mutation, ct);
        if (failure is not null)
        {
            var (reason, stop) = failure switch
            {
                SaveFailure.NotSaved notSaved => (notSaved.Reason, UndoStopReason.DatabaseSaveFailed),
                SaveFailure.PathMismatch mismatch =>
                    (DescribeMismatch(entry, mismatch), UndoStopReason.RestoredPathMismatch),
                _ => throw new UnreachableException(),
            };
            return new RevertOutcome.Failed(new UndoFailure(
                entry.RunId, entry.Seq, entry.FileId, entry.OldPath, currentPath, reason, stop));
        }

        _eventBus.Publish(new EntityEvent(EventTypeFor(kind), EntityTypeName(kind), entry.EntityId));
        return RevertOutcome.UndoneInstance;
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

    // Validates the restore target before any mutation, returning either the skip that halts the entry
    // or the resolved old folder id.
    private async Task<(RevertOutcome.Skipped? Skip, int OldFolderId)> PrepareRestoreTargetAsync(
        RevertRow entry, string currentPath, string oldDir, string oldBasename,
        CancellationToken ct)
    {
        // A missing original directory is never recreated: doing so could restore the file to a wrong
        // place when the original drive is offline or the folder was deleted. Directory.Exists returns
        // false without throwing on an unmapped or offline drive, so that case lands here too.
        if (!Directory.Exists(ToNative(oldDir)))
        {
            return (new RevertOutcome.Skipped(new UndoFailure(
                entry.RunId, entry.Seq, entry.FileId, entry.OldPath, currentPath,
                "skipped: original directory no longer exists",
                UndoStopReason.OriginalDirectoryUnavailable)), 0);
        }

        // The old slot must be free on both disk and database; an occupied slot is skipped, never
        // clobbered. A folder with no row holds no database collision. The disk check leaves out the file
        // itself: where a volume ignores case, a name that differs only by case is the file's own slot.
        int? existingFolderId = await _port.TryGetFolderIdAsync(oldDir, ct);
        if ((File.Exists(ToNative(entry.OldPath)) && !PathsEqual(entry.OldPath, currentPath))
            || (existingFolderId is int folderId
                && await _port.CollisionExistsAsync(folderId, oldBasename, entry.FileId, ct)))
        {
            return (new RevertOutcome.Skipped(new UndoFailure(
                entry.RunId, entry.Seq, entry.FileId, entry.OldPath, currentPath,
                "skipped: old location is occupied on disk or in the database",
                UndoStopReason.OriginalLocationOccupied)), 0);
        }

        return (null, existingFolderId ?? await _port.GetOrCreateFolderIdAsync(oldDir, ct));
    }

    // The Moved arm is unreachable while callers only ask about a move that did not happen. It maps to
    // a retryable reason so that arm becoming reachable cannot silently retire a row. Every member is
    // named, so a new MoveOutcome member fails the build instead of collapsing into a default.
    private static UndoStopReason StopFor(MoveOutcome outcome) => outcome switch
    {
        // Locked and TargetExists share one stop reason: an undo stop is retryable either way, so the
        // distinction changes no recovery route.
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
