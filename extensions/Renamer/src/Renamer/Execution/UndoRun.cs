using Cove.Core.Auth;
using Microsoft.Extensions.Logging;
using Renamer.Contracts;

namespace Renamer.Execution;

/// <summary>
/// Undo: replays the last recorded rename operation backwards, moving each file back to the path the
/// journal recorded for it.
/// </summary>
/// <remarks>It runs in the request, on the caller's own principal, and is never elevated.</remarks>
internal sealed partial class UndoRun(
    CoveRevertJournal journal, UndoReplayer replayer, IAuthorizationService authz, ILogger<UndoRun> log)
{
    // The journal rows read per page, in both the authorization walk and the replay.
    internal int PageSize { get; set; } = CoveRevertJournal.DefaultPageSize;

    /// <summary>Undoes the last operation, or answers null with no file moved where the caller may not.</summary>
    internal async Task<UndoResult?> RunAsync(CovePrincipal? caller, CancellationToken ct)
    {
        // A library nobody renames keeps its last batch replayable past the retention window, and the
        // panel already refuses that batch on the same constant. A restore the panel calls expired
        // must not succeed for a caller reaching the API directly.
        await journal.PurgeExpiredAsync(DateTime.UtcNow, ct);

        var target = await journal.ReadUndoTargetAsync(ct);
        if (target is null)
        {
            return new UndoRunAccumulator().ToResult();
        }

        string operationId = target.Value.OperationId;

        // Read before the per-kind gate: a settled operation answers "nothing to undo" for any caller
        // holding any kind's write permission, and a 403 here would disclose which kinds it renamed.
        var batch = await journal.ReadNextBatchAsync(
            operationId, CoveRevertJournal.FirstBatchTicks, CoveRevertJournal.FirstBatchRunId, ct);
        if (batch is null)
        {
            return new UndoRunAccumulator().ToResult();
        }

        // Every kind the operation renamed, all or nothing: undoing only the kinds a caller holds
        // permission for leaves one user action half reversed, with no coherent outcome to report.
        // Still before any disk touch, so an under-permissioned caller mutates nothing.
        foreach (var operationKind in await journal.ReadOperationKindsAsync(operationId, ct))
        {
            var (read, write) = EntityAccessGuard.PermissionsFor(operationKind);
            if (caller is null || !caller.Has(read) || !caller.Has(write))
            {
                return null;
            }
        }

        // Holding a kind's permissions is not access to every entity of that kind, and Cove evaluates the
        // read and the write scope apart, so both are asked. A caller who can read an entity may be
        // denied the file it would move back. One who can write but not read it sees no entity at all,
        // which the replay takes for a file that left the library and answers by deleting its row. Every
        // entity the operation would restore is authorized here, before the replay starts, so a refusal
        // has moved nothing.
        // One denied entity refuses the whole undo: restoring the rest leaves one user action half
        // reversed. The refusal names nothing, so it discloses no id.
        if (!await AuthorizeOperationEntitiesAsync(operationId, batch.Value, caller, ct))
        {
            return null;
        }

        // One accumulator for the whole operation: a per-batch one would report the last kind's
        // outcome as the run's. Pages fold into totals plus a bounded sample, because retaining every
        // page's entries rebuilds the library-sized value the paged read exists to avoid. The host log
        // receives the full detail per page.
        var accumulated = new UndoRunAccumulator();

        await ReplayOperationAsync(operationId, batch.Value, accumulated, ct);

        var result = accumulated.ToResult();
        LogUndoDone(operationId, result.Undone, result.SkippedCount, result.FailedCount);

        return result;
    }

    private async Task<bool> AuthorizeOperationEntitiesAsync(
        string operationId, RevertBatchSummary first, CovePrincipal? caller, CancellationToken ct)
    {
        RevertBatchSummary? authorizing = first;
        while (authorizing is not null)
        {
            var current = authorizing.Value;
            var (read, write) = EntityAccessGuard.PermissionsFor(current.Kind);

            var page = await journal.ReadBatchPageAsync(
                current.RunId, belowSeq: long.MaxValue, PageSize, ct);

            while (page.Count > 0)
            {
                // One page's ids and no more. A distinct set over the whole operation would grow with
                // the library, and re-asking about an id a page repeats costs less than holding one.
                var pageIds = new List<int>(page.Count);
                foreach (var row in page)
                {
                    pageIds.Add(row.EntityId);
                }

                foreach (string permission in new[] { read, write })
                {
                    var allowed = await EntityAccessGuard.AllowedOnlyAsync(
                        authz, caller, current.Kind, permission, pageIds, ct);
                    if (allowed.Count != pageIds.Count)
                    {
                        return false;
                    }
                }

                page = await journal.ReadBatchPageAsync(
                    current.RunId, page[^1].Seq, PageSize, ct);
            }

            // Its own cursor, so the replay still starts at the batch already read.
            authorizing = await journal.ReadNextBatchAsync(
                operationId, current.WrittenAtUtcTicks, current.RunId, ct);
        }

        return true;
    }

    private async Task ReplayOperationAsync(
        string operationId, RevertBatchSummary first, UndoRunAccumulator accumulated, CancellationToken ct)
    {
        // Newest batch of the operation first, then strictly older ones. A batch whose rows all failed
        // for a clearable reason still holds them, so the cursor moves the loop on, not their absence.
        RevertBatchSummary? batch = first;
        while (batch is not null)
        {
            var current = batch.Value;
            var page = await journal.ReadBatchPageAsync(
                current.RunId, belowSeq: long.MaxValue, PageSize, ct);

            while (page.Count > 0)
            {
                var pageBatch = new RevertBatch(current.RunId, current.Kind, page);

                // A row whose file came back is retired. A row that stopped for a cause the world can
                // clear stays, so the next undo acts on exactly the work still outstanding once that
                // cause is corrected: an offline source drive, a locked file, a missing folder.
                var run = await replayer.RevertAsync(
                    pageBatch,
                    async row =>
                    {
                        await journal.DeleteRowAsync(row.RunId, row.Seq, unrestorable: false, CancellationToken.None);
                        LogUndoRestored(row.RunId, current.Kind, row.EntityId, row.OldPath);
                    },
                    ct);

                LogUndoProblems(current.RunId, run);

                accumulated.Add(run);

                // A row that can never be restored is retired on the other counter; leaving it would
                // keep the panel promising work that will never happen. The decision reads the typed
                // stop reason, so rewording a human-facing message cannot change which rows are
                // deleted for good.
                foreach (var stopped in run.Failed.Concat(run.Skipped)
                    .Where(stopped => UndoTerminalClassifier.IsTerminal(stopped.Stop)))
                {
                    await journal.DeleteRowAsync(stopped.RunId, stopped.Seq, unrestorable: true, ct);
                }

                // The cursor is the lowest sequence this page returned and the next page returns only
                // rows strictly below it, so it decreases and the loop terminates whatever the outcomes
                // were.
                page = await journal.ReadBatchPageAsync(
                    current.RunId, page[^1].Seq, PageSize, ct);
            }

            // The outer cursor is this batch's (opened, run id) and decreases the same way.
            batch = await journal.ReadNextBatchAsync(
                operationId, current.WrittenAtUtcTicks, current.RunId, ct);
        }
    }

    // Writes no closing summary line: an undo replays as many pages as the batch has, and a "done"
    // line per page would report a fraction of the run as the whole of it. The caller writes it once.
    private void LogUndoProblems(string runId, UndoReplayer.UndoRunResult run)
    {
        foreach (var s in run.Skipped)
        {
            LogUndoSkipped(runId, s.FileId, s.Reason);
        }

        foreach (var f in run.Failed)
        {
            LogUndoFailed(runId, f.FileId, f.Reason);
        }

        // Restored anyway, minus a companion file. These are in no counted bucket, so this is the only
        // place a partial restore surfaces.
        foreach (var w in run.Warnings)
        {
            LogUndoSidecarStranded(runId, w.FileId, w.Detail);
        }
    }

    [LoggerMessage(
        EventId = 1010, Level = LogLevel.Information,
        Message = "[Renamer] undo {RunId}: {Kind} id={EntityId} restored to '{Old}'")]
    private partial void LogUndoRestored(string runId, RenamerFileKind kind, int entityId, string old);

    [LoggerMessage(
        EventId = 1011, Level = LogLevel.Information,
        Message = "[Renamer] undo {RunId}: file id={FileId} skipped: {Reason}")]
    private partial void LogUndoSkipped(string runId, int fileId, string reason);

    [LoggerMessage(
        EventId = 1012, Level = LogLevel.Warning,
        Message = "[Renamer] undo {RunId}: file id={FileId} FAILED: {Reason}")]
    private partial void LogUndoFailed(string runId, int fileId, string reason);

    [LoggerMessage(
        EventId = 1013, Level = LogLevel.Information,
        Message = "[Renamer] undo {RunId} done: {Undone} restored, {Skipped} skipped, {Failed} failed")]
    private partial void LogUndoDone(string runId, int undone, int skipped, int failed);

    // A sidecar that could not go back leaves its entry restored, so no counted bucket records it.
    [LoggerMessage(
        EventId = 1065, Level = LogLevel.Warning,
        Message = "[Renamer] undo {RunId}: file id={FileId} restored, but a companion file could not be: {Detail}")]
    private partial void LogUndoSidecarStranded(string runId, int fileId, string detail);
}
