using System.Collections.Concurrent;
using Cove.Core.Events;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Execution;

/// <summary>Renames a video or image when Cove reports it updated, if the user turned that on.</summary>
/// <remarks>The rename saves the item, which raises the same event again. Two checks end that loop.</remarks>
internal sealed partial class AutoRenamer(
    IExtensionServiceScopeFactory scopes, IEventBus eventBus, OptionsStore options, ILogger<AutoRenamer> log)
    : IDisposable
{
    /// <summary>Items whose next update event comes from this class's own save.</summary>
    /// <remarks>
    /// An unchanged plan ends the loop only when the names settle, and some templates give two names that
    /// alternate. Per item and not per file, because the event does not name the file. At worst one rename is
    /// skipped, when the user edits the item just as the save returns.
    /// </remarks>
    private readonly ConcurrentDictionary<(RenamerFileKind Kind, int EntityId), byte> _selfSaved = new();

    // Cove can report many items at once, and each run copies files and opens a database scope. The settings that
    // limit a rename job do not apply here.
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    /// <summary>Items with an update that waits for its turn.</summary>
    /// <remarks>
    /// A rename job reports its items as updated too. An undo of that job removes them here, or their turn would
    /// rename the restored files again.
    /// </remarks>
    private readonly ConcurrentDictionary<(RenamerFileKind Kind, int EntityId), byte> _waiting = new();

    public void Dispose() => _oneAtATime.Dispose();

    internal async Task UpdatedAsync(RenamerFileKind kind, ExtensionEvent evt, CancellationToken ct)
    {
        if (ReferenceEquals(evt.Data?.GetValueOrDefault("entity"), KindEvents.RestoredByUndo))
        {
            _waiting.TryRemove((kind, evt.EntityId), out _);
            return;
        }

        int entityId = evt.EntityId;
        var item = (kind, entityId);
        if (_selfSaved.TryRemove(item, out _))
        {
            return;
        }

        // After the check above: the event of this class's own save can arrive while its run is still going.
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

                var lookups = RouteLookups.From(saved, log);
                var plan = await services.GetRequiredService<RenamerPlanner>()
                    .PlanAsync(kind, entityId, saved, lookups, ct);

                // Nothing saved means no new event.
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

                // Before the save: the event can arrive before ExecuteAsync returns.
                _selfSaved[item] = 0;

                var executor = new RenamerExecutor(port, eventBus, journal, runId);

                // One automatic rename runs at a time. A rename job can still run beside it, and the executor
                // then uses the folder row that the other one made, so no folder map is needed.
                var result = await executor.ExecuteAsync(plan, saved, ct: ct);

                if (result.Renamed.Count == 0)
                {
                    // Nothing was saved, so no event comes. Left in place, this would swallow the user's next edit.
                    _selfSaved.TryRemove(item, out _);
                }

                LogAutoRenamerResult(kind, entityId, result);
            });
        }
        catch (OperationCanceledException)
        {
            // When the save did happen, this costs one more pass that changes nothing.
            _selfSaved.TryRemove(item, out _);
            throw;
        }
#pragma warning disable CA1031 // Host event-dispatch boundary: nothing may escape into the host.
        catch (Exception ex)
        {
            _selfSaved.TryRemove(item, out _);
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
        EventId = 1022, Level = LogLevel.Error,
        Message = "[Renamer] auto-renamer failed for {Kind} id={EntityId}")]
    private partial void LogAutoRenamerError(Exception ex, RenamerFileKind kind, int entityId);
}
