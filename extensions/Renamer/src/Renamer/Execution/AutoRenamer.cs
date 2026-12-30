using System.Collections.Concurrent;
using Cove.Core.Events;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Renamer.Jobs;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Execution;

/// <summary>Renames a video or image when Cove reports it updated, if the user turned that on.</summary>
/// <remarks>
/// A rename reports its item as updated too. This class ignores the reports of its own renames, and those of a
/// job that still moves other files of the item. It acts on the last report of a job, because the job used the
/// details from before it started, and the user may have edited the item since.
/// </remarks>
internal sealed partial class AutoRenamer(
    IExtensionServiceScopeFactory scopes, IEventBus eventBus, OptionsStore options, RenameRunner jobs,
    ILogger<AutoRenamer> log)
    : IDisposable
{
    // Cove can report many items at once, and each run copies files and opens a database scope. The settings that
    // limit a rename job do not apply here.
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    /// <summary>Items with an edit that waits for its turn.</summary>
    /// <remarks>An undo removes its items here, or their turn would rename the restored files again.</remarks>
    private readonly ConcurrentDictionary<(RenamerFileKind Kind, int EntityId), byte> _waiting = new();

    private readonly CancellationTokenSource _stop = new();

    public void Dispose()
    {
        _oneAtATime.Dispose();
        _stop.Dispose();
    }

    /// <summary>Stops the running rename and drops the waiting ones.</summary>
    internal void Stop() => _stop.Cancel();

    internal async Task UpdatedAsync(RenamerFileKind kind, ExtensionEvent evt, CancellationToken ct)
    {
        var payload = evt.Data?.GetValueOrDefault("entity");
        if (ReferenceEquals(payload, KindEvents.NotAnEdit))
        {
            return;
        }

        if (ReferenceEquals(payload, KindEvents.RestoredByUndo))
        {
            _waiting.TryRemove((kind, evt.EntityId), out _);
            return;
        }

        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, _stop.Token);
        try
        {
            await RenameAsync(kind, evt.EntityId, either.Token);
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            LogAutoRenamerStopped(kind, evt.EntityId);
        }
    }

    private async Task RenameAsync(RenamerFileKind kind, int entityId, CancellationToken ct)
    {
        var item = (kind, entityId);
        _waiting[item] = 0;
        await _oneAtATime.WaitAsync(ct);
        try
        {
            // Undone, or already renamed with the same edits by an earlier update of this item.
            if (!_waiting.TryRemove(item, out _))
            {
                return;
            }

            var saved = await options.LoadAsync(ct);
            if (!saved.AutoRenamerOnUpdate)
            {
                return;
            }

            // Elevated, because the event carries the account that made the edit, or none.
            await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
            {
                var port = services.GetRequiredService<IRenamerDataPort>();

                if (await port.LoadEntityAsync(kind, entityId, ct) is not { } entity)
                {
                    return;
                }

                var ownFiles = entity.Files.Select(f => f.FileId).ToHashSet();
                var takenByAJob = jobs.PlannedNames
                    .Where(planned => !ownFiles.Contains(planned.Value))
                    .ToDictionary(planned => planned.Key, _ => "", PathOps.PathComparer);
                // The job has to number around a name that a file already has.
                foreach (var file in entity.Files)
                {
                    takenByAJob.Remove(PathOps.JoinPath(file.ParentFolderPath, file.Basename));
                }

                string[] reserved = [.. takenByAJob.Keys];
                var plan = await services.GetRequiredService<RenamerPlanner>()
                    .PlanLoadedEntity(entity, saved, RouteLookups.From(saved, log), ct, takenByAJob);

                int actingFiles = plan.Items.Count(i =>
                    i.Status is RenamerStatus.Rename or RenamerStatus.Move);
                if (actingFiles == 0)
                {
                    return;
                }

                // One operation per edit, so that an undo reverses that edit alone. The journal is disposed here,
                // while still elevated, because that writes its last rows.
                var runId = Guid.NewGuid().ToString("N");
                await using var journal = services.GetRequiredService<CoveRevertJournal>();
                await journal.BeginBatchAsync(runId, runId, kind, DateTime.UtcNow, ct);

                var executor = new RenamerExecutor(port, eventBus, journal, runId)
                {
                    EventPayload = KindEvents.NotAnEdit,
                    ReservedNames = reserved,
                };

                // One automatic rename runs at a time. A rename job can still run beside it, and the executor
                // then uses the folder row that the other one made, so no folder map is needed.
                var result = await executor.ExecuteAsync(plan, saved, ct: ct);

                LogAutoRenamerResult(kind, entityId, result);
            });
        }
#pragma warning disable CA1031 // Host event-dispatch boundary: nothing may escape into the host.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogAutoRenamerError(ex, kind, entityId);
        }
#pragma warning restore CA1031
        finally
        {
            _oneAtATime.Release();
        }
    }

    private void LogAutoRenamerResult(RenamerFileKind kind, int entityId, RenamerExecutor.RenamerRunResult result)
    {
        foreach (var r in result.Renamed)
        {
            LogAutoRenamed(kind, entityId, r.Status, r.OldPath, r.NewPath);
            if (r.Reason is { Length: > 0 } warning)
            {
                LogAutoRenamedWithWarning(kind, entityId, warning);
            }
        }
        foreach (var f in result.Failed)
        {
            LogAutoRenamerFailed(kind, entityId, f.OldPath, f.NewPath, f.Reason ?? "no reason given");
        }
        foreach (var s in result.Skipped.Where(s => ScanBucket.Of(s.Status) == ScanBucketKind.Attention))
        {
            LogAutoRenamerSkipped(kind, entityId, s.Status, s.OldPath, s.Reason ?? "no reason given");
        }
    }

    [LoggerMessage(
        EventId = 1020, Level = LogLevel.Information,
        Message = "[Renamer] auto-renamer: {Kind} id={EntityId} {Status} '{Old}' -> '{New}'")]
    private partial void LogAutoRenamed(
        RenamerFileKind kind, int entityId, RenamerStatus status, string old, string @new);

    [LoggerMessage(
        EventId = 1023, Level = LogLevel.Warning,
        Message = "[Renamer] auto-renamer: {Kind} id={EntityId} renamed WITH a warning: {Reason}")]
    private partial void LogAutoRenamedWithWarning(RenamerFileKind kind, int entityId, string reason);

    [LoggerMessage(
        EventId = 1021, Level = LogLevel.Warning,
        Message = "[Renamer] auto-renamer: {Kind} id={EntityId} FAILED '{Old}' -> '{New}': {Reason}")]
    private partial void LogAutoRenamerFailed(
        RenamerFileKind kind, int entityId, string old, string @new, string reason);

    [LoggerMessage(
        EventId = 1024, Level = LogLevel.Warning,
        Message = "[Renamer] auto-renamer: {Kind} id={EntityId} {Status}, not renamed '{Old}': {Reason}")]
    private partial void LogAutoRenamerSkipped(
        RenamerFileKind kind, int entityId, RenamerStatus status, string old, string reason);

    [LoggerMessage(
        EventId = 1025, Level = LogLevel.Information,
        Message = "[Renamer] auto-renamer: {Kind} id={EntityId} stopped, because the extension is closing")]
    private partial void LogAutoRenamerStopped(RenamerFileKind kind, int entityId);

    [LoggerMessage(
        EventId = 1022, Level = LogLevel.Error,
        Message = "[Renamer] auto-renamer failed for {Kind} id={EntityId}")]
    private partial void LogAutoRenamerError(Exception ex, RenamerFileKind kind, int entityId);
}
