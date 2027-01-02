using System.Diagnostics.CodeAnalysis;
using Cove.Core.Events;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Planner;

using static Renamer.Execution.KindEvents;

namespace Renamer.Jobs;

// A null FreeSpaceProbe reads the real drive.
internal sealed record RenameRun(
    RenamerFileKind Kind,
    string OperationId,
    RenamerOptions Options,
    Func<string, long>? FreeSpaceProbe = null,
    int ChunkEntities = RenameRunner.ChunkEntities);

/// <summary>Plans and renames a list of items in chunks and journals each move.</summary>
/// <remarks>
/// Do not replace this with <c>IJobService.RunBatchAsync</c>. That has one limit for all units, while this
/// limits each pair of drives separately and stops a run whose target drive is too small.
/// </remarks>
internal sealed partial class RenameRunner(
    IExtensionServiceScopeFactory scopes, IEventBus eventBus, OptionsStore options, ILogger<RenameRunner> log)
{
    // Plans are kept for one chunk only, so a run over the whole library needs no more memory than a selection.
    internal const int ChunkEntities = 1000;

    /// <summary>The names that the running job still has to give to files and their captions, each with the file.</summary>
    /// <remarks>
    /// An auto-rename must leave them. Otherwise a file that the job numbered could take the name without the
    /// number, the job would give the numbered name to the next file, and neither rename could be undone.
    /// </remarks>
    internal IReadOnlyDictionary<string, int> PlannedNames { get; private set; } = NoNames;

    private static readonly Dictionary<string, int> NoNames = [];

    private readonly record struct BatchUnit(
        int EntityId,
        RenamerPlan Plan,
        (string OldFullPath, string NewFullPath, long SizeBytes) Move);

    // In files. Skipped counts what was skipped while moving, including the contested files, and PlanSkipped what
    // the planner skipped. A set Shortfall stops the run.
    private readonly record struct ChunkOutcome(
        int Renamed, int Skipped, int Failed, int ContestedFiles, int PlanSkipped, string? Shortfall);

    // In files. Skipped includes what the planner skipped, and the contested files.
    internal readonly record struct RunTally(
        int Renamed, int Skipped, int Failed, int ContestedFiles, string? Shortfall);

    // No paths, because an account without files.read can see a job's message.
    internal static string CountsText(int renamed, int skipped, int failed)
        => $"{(renamed == 0 ? "No" : renamed)} file{(renamed == 1 ? "" : "s")} renamed"
            + (skipped > 0 ? $", {skipped} skipped" : "")
            + (failed > 0 ? $", {failed} failed. Cove's log says why." : ".");

    // One selection is one operation, so one undo reverses all of it.
    internal async Task RunSelectionAsync(
        RenamerFileKind kind, IReadOnlyList<int> ids, IJobProgress progress, CancellationToken ct,
        Func<string, long>? freeSpaceProbe = null)
    {
        if (ids.Count == 0)
        {
            progress.Report(1d, "Nothing to rename.");
            return;
        }

        var saved = await options.LoadAsync(ct);

        var run = new RenameRun(kind, Guid.NewGuid().ToString("N"), saved, freeSpaceProbe);
        var chunks = ids.Chunk(ChunkEntities).ToAsyncEnumerable();
        var runProgress = new RunProgress(progress);
        await CountWorkAsync(run, chunks, runProgress, ct);
        runProgress.CountingDone();
        var tally = await RunRenameChunksAsync(run, chunks, runProgress, ct);
        progress.Report(1d, SelectionEnding(tally));
    }

    internal static string SelectionEnding(RunTally tally)
    {
        string counts = CountsText(tally.Renamed, tally.Skipped, tally.Failed);
        string note = RefusedNote(tally.ContestedFiles);
        if (tally.Shortfall is not null)
        {
            return $"Stopped early: not enough free space. {counts} Cove's log names the drive.{note}";
        }

        if (tally.Renamed > 0 || tally.Failed > 0 || tally.Skipped > tally.ContestedFiles)
        {
            return counts + note;
        }

        return tally.ContestedFiles switch
        {
            0 => "Nothing to rename.",
            1 => "No files renamed. 1 skipped, because Cove has more than one record for it.",
            _ => $"No files renamed. {tally.ContestedFiles} skipped, because Cove has more than one record for each.",
        };
    }

    internal Task CountKindAsync(
        RenameRun run, AllowedIds allowedIds, RunProgress progress, CancellationToken ct)
        => CountWorkAsync(run, ChunksOfKind(run, allowedIds, ct), progress, ct);

    // A cancelled run leaves the finished chunks renamed and undoable.
    internal Task<RunTally> RunKindAsync(
        RenameRun run, AllowedIds allowedIds, RunProgress progress, CancellationToken ct)
        => RunRenameChunksAsync(run, ChunksOfKind(run, allowedIds, ct), progress, ct);

    // The cursor is the item id, which a rename never changes, so the run neither skips nor repeats a page.
    private IAsyncEnumerable<IReadOnlyList<int>> ChunksOfKind(
        RenameRun run, AllowedIds allowedIds, CancellationToken ct)
        => EntityAccessGuard.AllowedPagesAsync(
            run.Kind,
            (after, token) => RunAsSystem.RunInSystemScopeAsync(
                scopes,
                services => services.GetRequiredService<IRenamerDataPort>()
                    .LoadEntityIdPageAsync(run.Kind, after, run.ChunkEntities, token)),
            allowedIds,
            ct);

    // Keeps only the totals. Each chunk is planned again when it runs, because the plans of a whole library do
    // not fit in memory and the renames before it can change its names.
    private async Task CountWorkAsync(
        RenameRun run, IAsyncEnumerable<IReadOnlyList<int>> chunks, RunProgress progress, CancellationToken ct)
    {
        var lookups = RouteLookups.From(run.Options, log);
        await foreach (var ids in chunks.WithCancellation(ct))
        {
            await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
            {
                var planner = services.GetRequiredService<RenamerPlanner>();
                foreach (var entity in await services.GetRequiredService<IRenamerDataPort>()
                    .LoadEntitiesAsync(run.Kind, ids, ct))
                {
                    ct.ThrowIfCancellationRequested();

                    var plan = await planner.PlanLoadedEntity(entity, run.Options, lookups, ct);
                    int skipped = 0;
                    progress.Count(ActingUnits(plan, entity, ref skipped).Select(BytesToCopy));
                }
            });
        }
    }

    private static long BytesToCopy(BatchUnit unit)
        => VolumeClassifier.SameVolume(unit.Move.OldFullPath, unit.Move.NewFullPath) ? 0 : unit.Move.SizeBytes;

    private async Task<RunTally> RunRenameChunksAsync(
        RenameRun run,
        IAsyncEnumerable<IReadOnlyList<int>> chunks,
        RunProgress progress,
        CancellationToken ct)
    {
        var freeSpaceProbe = run.FreeSpaceProbe ?? FreeSpaceGuard.AvailableFreeSpace;

        var lookups = RouteLookups.From(run.Options, log);

        // The journal has a scope of its own, because all workers share it and a DbContext is not thread-safe.
        // It needs no elevation: Cove's permission filters do not cover this extension's tables.
        await using var journalScope = scopes.CreateAsyncScope();
        // Disposed here, not by its scope. Disposing writes the last rows, and Cove cannot save once the
        // scope is being disposed.
        await using var journal = journalScope.ServiceProvider.GetRequiredService<CoveRevertJournal>();

        int renamed = 0, skipped = 0, failed = 0, contested = 0, planSkipped = 0;
        string? shortfall = null;

        await foreach (var chunk in chunks.WithCancellation(ct))
        {
            ct.ThrowIfCancellationRequested();

            var outcome = await RunRenameChunkAsync(
                run, chunk, lookups, journal, freeSpaceProbe, progress, ct);

            renamed += outcome.Renamed;
            skipped += outcome.Skipped;
            failed += outcome.Failed;
            contested += outcome.ContestedFiles;
            planSkipped += outcome.PlanSkipped;

            if (outcome.Shortfall is not null)
            {
                shortfall = outcome.Shortfall;
                break;
            }
        }

        return new RunTally(renamed, skipped + planSkipped, failed, contested, shortfall);
    }

    // Pairs of drives run one after another, each with its own limit. Every worker opens its own scope: Cove turns
    // off EF's check for threads sharing a context, so a shared one would corrupt data without an error.
    private async Task<ChunkOutcome> RunRenameChunkAsync(
        RenameRun run,
        IReadOnlyList<int> ids,
        RouteLookups lookups,
        CoveRevertJournal journal,
        Func<string, long> freeSpaceProbe,
        RunProgress progress,
        CancellationToken ct)
    {
        var runId = Guid.NewGuid().ToString("N");

        LogBatchStarted(runId, run.Kind, ids.Count);

        LogPlanningStarted(runId, run.Kind, ids.Count);

        // Sequential, so that numbers added to equal names are always given in the same order.
        var (planned, planSkipped) = await PlanChunkAsync(run, ids, lookups, runId, progress, ct);

        var (acting, contestedFiles) = await SelectUncontestedAsync(planned, runId, ct);
        progress.Selected(planned.Select(BytesToCopy), acting.Select(BytesToCopy));

        // Refused before anything is written, so a refused chunk leaves no batch and no folder row.
        var shortfall = FreeSpaceGuard.Shortfall(
            acting.Select(u => u.Move), run.Options.FreeSpaceHeadroomBytes, freeSpaceProbe);
        if (shortfall.Count > 0)
        {
            string detail = string.Join("; ",
                shortfall.Select(s => $"{s.Volume}: need {s.Needed} bytes, {s.Available} free"));
            // Logged and not in the job's message, because an account without files.read can see that message.
            LogOutOfSpace(runId, detail);
            LogBatchDone(runId, 0, contestedFiles, 0);
            return new ChunkOutcome(0, contestedFiles, 0, contestedFiles, planSkipped, detail);
        }

        // No batch for a chunk with nothing to rename, or the settings page would offer an empty undo.
        if (acting.Count == 0)
        {
            LogBatchDone(runId, 0, contestedFiles, 0);
            return new ChunkOutcome(0, contestedFiles, 0, contestedFiles, planSkipped, null);
        }

        // Created here and not in the workers, because two of them could create the same folder row at once.
        var folderIdByPath = await ResolveDestinationFoldersAsync(acting, ct);

        await journal.BeginBatchAsync(runId, run.OperationId, run.Kind, DateTime.UtcNow, ct);

        LogPlanningDone(runId, acting.Count, ids.Count);

        // One worker takes all files of an item. An item with a file for another drive counts as a copy to that
        // drive, so that the limit for those copies holds.
        var partitions = FreeSpaceGuard.PartitionByPair(
            acting.GroupBy(u => u.EntityId).Select(files => files.ToList()),
            files =>
            {
                var move = files.MinBy(u => VolumeClassifier.SameVolume(u.Move.OldFullPath, u.Move.NewFullPath)).Move;
                return (move.OldFullPath, move.NewFullPath);
            });

        int totalRenamed = 0, totalSkipped = contestedFiles, totalFailed = 0;
        int done = 0;

        // Auto-rename would move the files that are still to come, so only the last event may start it. That one
        // is needed, because the user may have edited the item since the plan was made.
        async ValueTask RunItemAsync(List<BatchUnit> files, CancellationToken token)
        {
            bool several = files.Count > 1;
            bool renamed = false;
            foreach (var unit in files)
            {
                token.ThrowIfCancellationRequested();
                renamed |= await RunUnitAsync(unit, several ? NotAnEdit : null, token);
            }

            if (several && renamed)
            {
                eventBus.Publish(
                    new EntityEvent(EventTypeFor(run.Kind), EntityTypeName(run.Kind), files[0].EntityId));
            }
        }

        async Task<bool> RunUnitAsync(BatchUnit unit, object? eventPayload, CancellationToken token)
        {
            // Logged before the move, because a large copy can take long and the log then shows which file it is.
            bool crossVolume = !VolumeClassifier.SameVolume(unit.Move.OldFullPath, unit.Move.NewFullPath);
            long sizeMb = unit.Move.SizeBytes / (1024 * 1024);
            int doneNow = Volatile.Read(ref done);
            LogItemStarting(runId, doneNow, acting.Count, run.Kind, unit.EntityId,
                crossVolume, sizeMb, unit.Move.OldFullPath);

            var fileProgress = progress.StartFile(BytesToCopy(unit));
            var result = await RunAsSystem.RunInSystemScopeAsync(scopes, services =>
            {
                var exec = new RenamerExecutor(
                    services.GetRequiredService<IRenamerDataPort>(), eventBus, journal, runId,
                    new CrossVolumeMover { Copied = fileProgress.Copied, Checked = fileProgress.Checked })
                {
                    EventPayload = eventPayload,
                    FreeSpaceProbe = freeSpaceProbe,
                };
                return exec.ExecuteAsync(unit.Plan, run.Options, folderIdByPath, token);
            });
            LogBatchItem(runId, run.Kind, unit.EntityId, result);

            Interlocked.Add(ref totalRenamed, result.Renamed.Count);
            Interlocked.Add(ref totalSkipped, result.Skipped.Count);
            Interlocked.Add(ref totalFailed, result.Failed.Count);

            Interlocked.Increment(ref done);
            fileProgress.Done();
            return result.Renamed.Count > 0;
        }

        var plannedNames = new Dictionary<string, int>(PathOps.PathComparer);
        foreach (var item in acting.Select(u => u.Plan.Items[0]))
        {
            foreach (string path in (item.CaptionMoves ?? []).Select(c => c.To).Prepend(item.NewFullPath))
            {
                plannedNames[path] = item.FileId;
            }
        }

        PlannedNames = plannedNames;
        try
        {
            foreach (var (pair, pairItems) in partitions)
            {
                ct.ThrowIfCancellationRequested();

                int degree = pair == FreeSpaceGuard.SameVolumePair
                    ? run.Options.SameVolumeConcurrency
                    : run.Options.CrossVolumeConcurrency;
                await Parallel.ForEachAsync(pairItems,
                    new ParallelOptions { MaxDegreeOfParallelism = degree, CancellationToken = ct },
                    RunItemAsync);
            }
        }
        finally
        {
            PlannedNames = NoNames;
        }

        LogBatchDone(runId, totalRenamed, totalSkipped, totalFailed);
        return new ChunkOutcome(totalRenamed, totalSkipped, totalFailed, contestedFiles, planSkipped, null);
    }

    private Task<(List<BatchUnit> Units, int Skipped)> PlanChunkAsync(
        RenameRun run,
        IReadOnlyList<int> ids,
        RouteLookups lookups,
        string runId,
        RunProgress progress,
        CancellationToken ct)
    {
        return RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            var units = new List<BatchUnit>();
            int skipped = 0;
            var port = services.GetRequiredService<IRenamerDataPort>();
            var planner = services.GetRequiredService<RenamerPlanner>();

            // In the caller's order, whatever order the database returns. An id with no item was deleted meanwhile.
            var loaded = await port.LoadEntitiesAsync(run.Kind, ids, ct);
            var byId = new Dictionary<int, RenamerEntity>(loaded.Count);
            foreach (var entity in loaded)
            {
                byId[entity.EntityId] = entity;
            }

            var claimedTargets = new Dictionary<string, string>(PathOps.PathComparer);
            int planIndex = 0;
            foreach (var id in ids)
            {
                ct.ThrowIfCancellationRequested();

                int actingThisItem = 0;
                if (byId.TryGetValue(id, out var entity))
                {
                    var plan = await planner.PlanLoadedEntity(entity, run.Options, lookups, ct, claimedTargets);

                    var acting = ActingUnits(plan, entity, ref skipped);
                    units.AddRange(acting);
                    actingThisItem = acting.Count;
                }

                LogItemPlanned(runId, ++planIndex, ids.Count, id, actingThisItem);
                progress.Planned();
            }

            return (units, skipped);
        });
    }

    // The files that will be renamed. A file that needs the user's attention adds to skipped.
    private static List<BatchUnit> ActingUnits(RenamerPlan plan, RenamerEntity entity, ref int skipped)
    {
        var sizeByFileId = entity.Files.ToDictionary(f => f.FileId, f => f.SizeBytes);
        var units = new List<BatchUnit>();
        foreach (var item in plan.Items)
        {
            if (item.Status is not (RenamerStatus.Rename or RenamerStatus.Move))
            {
                if (ScanBucket.Of(item.Status) == ScanBucketKind.Attention)
                {
                    skipped++;
                }

                continue;
            }

            long size = sizeByFileId.GetValueOrDefault(item.FileId);
            var unitPlan = new RenamerPlan(plan.EntityId, plan.Kind, [item]);
            units.Add(new BatchUnit(plan.EntityId, unitPlan,
                (item.OldFullPath, item.NewFullPath, size)));
        }

        return units;
    }

    private async Task<(List<BatchUnit> Acting, int ContestedFiles)> SelectUncontestedAsync(
        List<BatchUnit> planned, string runId, CancellationToken ct)
    {
        // One unit per file, because a request can name the same item twice. On a case-sensitive volume in
        // Windows or macOS this can refuse two files that differ only by case, which is safe.
        var bySourcePath = planned
            .GroupBy(u => PathOps.NormalizeSlash(u.Move.OldFullPath), PathOps.PathComparer)
            .ToList();

        // Two rows can name one file, and renaming for one of them takes it away from the other, so neither is
        // renamed. The database is asked, because the other row may be in another chunk or kind.
        IReadOnlyDictionary<string, int> claimsByPath = new Dictionary<string, int>();
        if (bySourcePath.Count > 0)
        {
            claimsByPath = await RunAsSystem.RunInSystemScopeAsync(scopes, services =>
                services.GetRequiredService<IRenamerDataPort>()
                    .CountSourcePathClaimsAsync([.. bySourcePath.Select(g => g.Key)], ct));
        }

        var acting = new List<BatchUnit>(planned.Count);
        int contestedFiles = 0;
        foreach (var claimants in bySourcePath)
        {
            int rows = claimants.Select(u => u.Plan.Items[0].FileId).Distinct().Count();
            int claims = Math.Max(rows, claimsByPath.GetValueOrDefault(claimants.Key));
            if (claims == 1)
            {
                acting.Add(claimants.First());
                continue;
            }

            contestedFiles += rows;
            LogContestedSourcePath(runId, claimants.Key, claims);
        }

        return (acting, contestedFiles);
    }

    private async Task<Dictionary<string, int>> ResolveDestinationFoldersAsync(
        List<BatchUnit> acting, CancellationToken ct)
    {
        var folderIdByPath = new Dictionary<string, int>(DestinationResolver.SourcePathComparer);
        await RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            var port = services.GetRequiredService<IRenamerDataPort>();
            foreach (var unit in acting)
            {
                var planItem = unit.Plan.Items[0];
                if (planItem.Status == RenamerStatus.Move
                    && !folderIdByPath.ContainsKey(planItem.TargetFolderPath))
                {
                    folderIdByPath[planItem.TargetFolderPath] =
                        await port.GetOrCreateFolderIdAsync(planItem.TargetFolderPath, ct);
                }
            }
        });

        return folderIdByPath;
    }

    // Goes into the job's message, because these files appear nowhere else but the log.
    private static string RefusedNote(int contestedFiles) => contestedFiles switch
    {
        0 => "",
        1 => " 1 of the skipped files has more than one record in Cove.",
        _ => $" {contestedFiles} of the skipped files have more than one record in Cove.",
    };

    private void LogBatchItem(string runId, RenamerFileKind kind, int entityId, RenamerExecutor.RenamerRunResult result)
    {
        foreach (var r in result.Renamed)
        {
            LogItemRenamed(runId, kind, entityId, r.Status, r.OldPath, r.NewPath);
            if (r.Reason is { Length: > 0 } warning)
            {
                LogItemRenamedWithWarning(runId, kind, entityId, warning);
            }
        }

        foreach (var s in result.Skipped)
        {
            LogItemSkipped(runId, kind, entityId, s.Status, s.Reason ?? "no reason given");
        }

        foreach (var f in result.Failed)
        {
            LogItemFailed(runId, kind, entityId, f.OldPath, f.NewPath, f.Reason ?? "no reason given");
        }
    }

    [LoggerMessage(
        EventId = 1000, Level = LogLevel.Information,
        Message = "[Renamer] batch {RunId} ({Kind}) started: {Count} item(s)")]
    private partial void LogBatchStarted(string runId, RenamerFileKind kind, int count);

    [LoggerMessage(
        EventId = 1001, Level = LogLevel.Information,
        Message = "[Renamer] batch {RunId}: {Kind} id={EntityId} {Status} '{Old}' -> '{New}'")]
    private partial void LogItemRenamed(
        string runId, RenamerFileKind kind, int entityId, RenamerStatus status, string old, string @new);

    [LoggerMessage(
        EventId = 1002, Level = LogLevel.Information,
        Message = "[Renamer] batch {RunId}: {Kind} id={EntityId} skipped ({Status}): {Reason}")]
    private partial void LogItemSkipped(
        string runId, RenamerFileKind kind, int entityId, RenamerStatus status, string reason);

    [LoggerMessage(
        EventId = 1014, Level = LogLevel.Warning,
        Message = "[Renamer] batch {RunId}: {Kind} id={EntityId} renamed WITH a warning: {Reason}")]
    private partial void LogItemRenamedWithWarning(string runId, RenamerFileKind kind, int entityId, string reason);

    [LoggerMessage(
        EventId = 1003, Level = LogLevel.Warning,
        Message = "[Renamer] batch {RunId}: {Kind} id={EntityId} FAILED '{Old}' -> '{New}': {Reason}")]
    private partial void LogItemFailed(
        string runId, RenamerFileKind kind, int entityId, string old, string @new, string reason);

    [LoggerMessage(
        EventId = 1004, Level = LogLevel.Information,
        Message = "[Renamer] batch {RunId} done: {Renamed} renamed, {Skipped} skipped, {Failed} failed")]
    private partial void LogBatchDone(string runId, int renamed, int skipped, int failed);

    [LoggerMessage(
        EventId = 1005, Level = LogLevel.Information,
        Message = "[Renamer] batch {RunId} ({Kind}): planning {Count} item(s)…")]
    private partial void LogPlanningStarted(string runId, RenamerFileKind kind, int count);

    [LoggerMessage(
        EventId = 1006, Level = LogLevel.Debug,
        Message = "[Renamer] batch {RunId}: planning {Index}/{Count} id={EntityId}: {ActingFiles} file(s) will act")]
    private partial void LogItemPlanned(string runId, int index, int count, int entityId, int actingFiles);

    [LoggerMessage(
        EventId = 1007, Level = LogLevel.Information,
        Message = "[Renamer] batch {RunId}: planning complete: {Acting} file(s) will act across {Planned} item(s)")]
    private partial void LogPlanningDone(string runId, int acting, int planned);

    [LoggerMessage(
        EventId = 1009, Level = LogLevel.Warning,
        Message = "[Renamer] batch {RunId}: {Claims} file rows name the source path '{Path}', so none of them renamed")]
    private partial void LogContestedSourcePath(string runId, string path, int claims);

    [LoggerMessage(
        EventId = 1010, Level = LogLevel.Warning,
        Message = "[Renamer] batch {RunId} refused, not enough free space: {Shortfall}")]
    private partial void LogOutOfSpace(string runId, string shortfall);

    // Debug, so that a rename writes one line per file at Cove's default level.
    [LoggerMessage(
        EventId = 1008, Level = LogLevel.Debug,
        Message = "[Renamer] batch {RunId}: {Done}/{Total} starting {Kind} id={EntityId} (crossVolume={CrossVolume}, {SizeMb} MB) '{Old}'")]
    [SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters",
        Justification = "Each parameter is one placeholder of the structured log message.")]
    private partial void LogItemStarting(
        string runId, int done, int total, RenamerFileKind kind, int entityId, bool crossVolume, long sizeMb, string old);
}
