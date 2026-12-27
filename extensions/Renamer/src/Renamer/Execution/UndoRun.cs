using Cove.Core.Auth;
using Microsoft.Extensions.Logging;
using Renamer.Contracts;

namespace Renamer.Execution;

/// <summary>Undoes the last rename, in the request and with the caller's own permissions.</summary>
internal sealed partial class UndoRun(
    CoveRevertJournal journal, UndoReplayer replayer, IAuthorizationService authz, ILogger<UndoRun> log)
{
    internal int PageSize { get; set; } = CoveRevertJournal.DefaultPageSize;

    /// <summary>Null when the caller may not undo it. No file has moved then.</summary>
    internal async Task<UndoResult?> RunAsync(CovePrincipal? caller, CancellationToken ct)
    {
        // The settings page already refuses an expired batch. A direct call to the API must not get past that.
        await journal.PurgeExpiredAsync(DateTime.UtcNow, ct);

        var target = await journal.ReadUndoTargetAsync(ct);
        if (target is null)
        {
            return new UndoRunAccumulator().ToResult();
        }

        string operationId = target.Value.OperationId;

        // Before the permission check: a refusal here would tell the caller which kinds were renamed.
        var batch = await journal.ReadNextBatchAsync(
            operationId, CoveRevertJournal.FirstBatchTicks, CoveRevertJournal.FirstBatchRunId, ct);
        if (batch is null)
        {
            return new UndoRunAccumulator().ToResult();
        }

        // All kinds or none. Undoing only some would leave one user action half reversed.
        foreach (var operationKind in await journal.ReadOperationKindsAsync(operationId, ct))
        {
            var (read, write) = EntityAccessGuard.PermissionsFor(operationKind);
            if (caller is null || !caller.Has(read) || !caller.Has(write))
            {
                return null;
            }
        }

        // Read and write are both checked for every item, before any file moves. Cove limits them separately,
        // and an item the caller cannot read would look like a deleted one, whose journal row the replay removes.
        // One refused item refuses the whole undo, and the answer does not say which.
        if (!await AuthorizeOperationEntitiesAsync(operationId, batch.Value, caller, ct))
        {
            return null;
        }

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
                // Per page. A set of all ids would grow with the library.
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

            authorizing = await journal.ReadNextBatchAsync(
                operationId, current.WrittenAtUtcTicks, current.RunId, ct);
        }

        return true;
    }

    private async Task ReplayOperationAsync(
        string operationId, RevertBatchSummary first, UndoRunAccumulator accumulated, CancellationToken ct)
    {
        RevertBatchSummary? batch = first;
        while (batch is not null)
        {
            var current = batch.Value;
            var page = await journal.ReadBatchPageAsync(
                current.RunId, belowSeq: long.MaxValue, PageSize, ct);

            while (page.Count > 0)
            {
                var pageBatch = new RevertBatch(current.RunId, current.Kind, page);

                // A row that stopped for a reason that can go away stays, so that the user can undo again.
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

                // A row that can never be restored goes too, or the settings page would keep offering it.
                foreach (var stopped in run.Failed.Concat(run.Skipped)
                    .Where(stopped => UndoTerminalClassifier.IsTerminal(stopped.Stop)))
                {
                    await journal.DeleteRowAsync(stopped.RunId, stopped.Seq, unrestorable: true, ct);
                }

                page = await journal.ReadBatchPageAsync(
                    current.RunId, page[^1].Seq, PageSize, ct);
            }

            batch = await journal.ReadNextBatchAsync(
                operationId, current.WrittenAtUtcTicks, current.RunId, ct);
        }
    }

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

        // These entries count as restored, so only the log shows what is missing.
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

    [LoggerMessage(
        EventId = 1065, Level = LogLevel.Warning,
        Message = "[Renamer] undo {RunId}: file id={FileId} restored, but a companion file could not be: {Detail}")]
    private partial void LogUndoSidecarStranded(string runId, int fileId, string detail);
}
