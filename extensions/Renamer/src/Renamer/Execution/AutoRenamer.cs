using System.Collections.Concurrent;
using Cove.Core.Events;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Execution;

/// <summary>
/// The optional auto-renamer hook: reacts to the host's fire-and-forget <c>video.updated</c> and
/// <c>image.updated</c> events and re-renames the touched item through the planner and executor.
/// </summary>
/// <remarks>
/// The executor's save re-raises <c>video.updated</c>, which re-enters this handler, so an
/// unconditional execute would loop. The plan for the single touched id is built first and the
/// handler stops before the executor when no item acts: no save, no re-raised event. Audio and text
/// updates are not handled here; they stay reachable through the job and API surface. One instance
/// serves every event, because it remembers its own saves between them.
/// </remarks>
internal sealed partial class AutoRenamer(
    IExtensionServiceScopeFactory scopes, IEventBus eventBus, OptionsStore options, ILogger<AutoRenamer> log)
{
    /// <summary>The entities whose next update event is this handler's own save coming back.</summary>
    /// <remarks>
    /// The idempotency guard breaks the loop only where the plan converges. A pair of names that map
    /// to each other never converges, so each pass acts, saves and re-raises, and one entity can hold
    /// several files, so a pass can raise more events than started it. Keyed by entity because the
    /// host raises its event per entity, so the file that moved is not recoverable from the event. An
    /// entry is claimed before the executor runs and consumed by the first event that follows, so the
    /// worst case is one skipped rename on an entity edited in the same instant its own save returned.
    /// </remarks>
    private readonly ConcurrentDictionary<(RenamerFileKind Kind, int EntityId), byte> _selfSaved = new();

    internal async Task UpdatedAsync(RenamerFileKind kind, int entityId, CancellationToken ct)
    {
        var selfSaveKey = (kind, entityId);
        if (_selfSaved.TryRemove(selfSaveKey, out _))
        {
            // This event is the save this handler just made. Stopping at the plan would not work: it
            // cannot tell the two apart, and would act again on a template whose output does not settle.
            return;
        }

        try
        {
            var saved = await options.LoadAsync(ct);
            if (!saved.AutoRenamerOnUpdate)
            {
                return;
            }

            // One elevated scope for the whole handler, from the seam that elevates as it creates. The
            // hook carries whichever principal made the edit, or none, and a scope running half its
            // work as System surfaces only as an empty result much later.
            await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
            {
                var port = services.GetRequiredService<IRenamerDataPort>();

                // A matched studio, tag or path rule relocates the edited item, exactly as a preview
                // or a batch would. Only the edited entity is planned, so this moves nothing else.
                var lookups = RouteLookups.From(saved, log);
                var plan = await services.GetRequiredService<RenamerPlanner>()
                    .PlanAsync(kind, entityId, saved, lookups, ct);

                // Re-entrancy guard: nothing moves, so the executor is not touched, no save happens,
                // and the save-event-re-enter loop never starts. Gated items land here too.
                int actingFiles = plan.Items.Count(i =>
                    i.Status is RenamerStatus.Rename or RenamerStatus.Move);
                if (actingFiles == 0)
                {
                    return;
                }

                // The batch opens only on the acting path, so an edit that renames nothing leaves no
                // zero-file operation for the undo panel to describe. Each edit is its own user action,
                // so each gets its own operation id and its undo reaches that edit alone. The journal
                // instance is shared with the executor so its rows land under this batch. It is disposed
                // here and not with the scope, so its last rows are saved while still elevated.
                var runId = Guid.NewGuid().ToString("N");
                await using var journal = services.GetRequiredService<CoveRevertJournal>();
                await journal.BeginBatchAsync(runId, runId, kind, DateTime.UtcNow, ct);

                // Claimed before the save that raises the event: the host dispatches fire-and-forget,
                // so the event can re-enter this handler before ExecuteAsync returns.
                _selfSaved[selfSaveKey] = 0;

                var executor = new RenamerExecutor(port, eventBus, journal, runId);

                // No pre-resolved folder map: this call is not parallelized, so the executor resolves
                // the destination folder itself.
                var result = await executor.ExecuteAsync(plan, saved, ct: ct);

                if (result.Renamed.Count == 0)
                {
                    // Nothing saved, so no event is coming to consume the claim. A claim nothing
                    // consumes is taken by the user's next genuine edit, muting the hook for this item.
                    _selfSaved.TryRemove(selfSaveKey, out _);
                }

                LogAutoRenamerResult(kind, entityId, result);
            });
        }
        catch (OperationCanceledException)
        {
            // Cancellation flows as cancellation. Releasing a claim the save already raised an event
            // for costs one extra idempotent pass; leaving one behind silently skips the user's next
            // edit of this entity.
            _selfSaved.TryRemove(selfSaveKey, out _);
            throw;
        }
#pragma warning disable CA1031 // Host event-dispatch boundary: nothing may escape into the host.
        catch (Exception ex)
        {
            // The host dispatches fire-and-forget and logs an escaped exception with no clue which
            // item failed. Auto-renamer is an opt-in convenience, so record the entity and stop; the
            // next update or a manual rename gets a fresh attempt.
            _selfSaved.TryRemove(selfSaveKey, out _);
            LogAutoRenamerError(ex, kind, entityId);
        }
#pragma warning restore CA1031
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
        EventId = 1022, Level = LogLevel.Error,
        Message = "[Renamer] auto-renamer failed for {Kind} id={EntityId}")]
    private partial void LogAutoRenamerError(Exception ex, RenamerFileKind kind, int entityId);
}
