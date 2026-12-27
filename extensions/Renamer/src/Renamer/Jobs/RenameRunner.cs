using System.Diagnostics.CodeAnalysis;
using Cove.Core.Events;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Renamer.Execution;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Jobs;

// One rename run's fixed settings, carried whole from the entry point down to the chunk body. A null
// FreeSpaceProbe measures the real volume.
internal sealed record RenameRun(
    RenamerFileKind Kind,
    int TotalEntities,
    string OperationId,
    RenamerOptions Options,
    Func<string, long>? FreeSpaceProbe = null,
    int ChunkEntities = RenameRunner.ChunkEntities);

/// <summary>
/// The selected-item rename path: the "Rename selected" action's job body. It splits the selection
/// into chunks, plans and executes each one through <see cref="RenamerExecutor"/>, and journals what
/// it moved so undo can replay it. <see cref="LibraryRenameJob"/> drives it for the whole library.
/// </summary>
/// <remarks>
/// It schedules its own work rather than handing the units to Cove's <c>IJobService</c>
/// <c>RunBatchAsync</c>, which bounds one worker count over a flat list, runs every unit, and reports
/// one of succeeded, failed or skipped. A rename bounds concurrency per (source, destination) disk
/// pair, stops a run whose destination cannot fit the chunk before any journal batch is opened, and
/// distinguishes a planner skip, a contested path, a move-time skip and a disk-full skip. The
/// per-pair bound is what a substitution would quietly lose, because every file would still be
/// renamed.
/// </remarks>
internal sealed partial class RenameRunner(
    IExtensionServiceScopeFactory scopes, IEventBus eventBus, OptionsStore options, ILogger<RenameRunner> log)
{
    // The fraction of a chunk's progress bar the planning pass owns, execution taking the rest. The
    // split is cosmetic: both passes scale linearly, so the bar only advances.
    private const double PlanningProgressShare = 0.5;

    // The entities a rename run plans and executes before starting the next chunk. A run's plans,
    // projected moves and destination-folder map are released with each chunk, so a whole-library run
    // costs what one full selection costs.
    internal const int ChunkEntities = 1000;

    // One acting file's unit of execution work. The move tuple partitions same- from cross-volume
    // and re-checks free space in flight; the entity id is for per-item logging.
    private readonly record struct BatchUnit(
        int EntityId,
        RenamerPlan Plan,
        (string OldFullPath, string NewFullPath, long SizeBytes) Move);

    // What one chunk did. Skipped counts move-time skips and the contested files, PlanSkipped the
    // files the planner skipped. Shortfall, when set, is the free-space refusal that stops the run.
    private readonly record struct ChunkOutcome(
        int Renamed, int Skipped, int Failed, int ContestedFiles, int PlanSkipped, string? Shortfall);

    // What one run did, in files. Skipped includes the planner's skips. Shortfall, when set, is the
    // free-space refusal that stopped it.
    internal readonly record struct RunTally(int Renamed, int Skipped, int Failed, string? Shortfall);

    // Maps one slice's progress onto its share of a run over `total` entities, clamped so a report
    // below 0 cannot step the bar backward. With holdFinal a report that would complete the run is
    // dropped, so only the caller's own closing report lands the bar.
    internal sealed class SliceProgress(
        IJobProgress inner, int offset, int share, int total, bool holdFinal = false) : IJobProgress
    {
        public void Report(double percent, string? message = null)
        {
            double scaled = Math.Clamp(
                (offset + (Math.Clamp(percent, 0d, 1d) * share)) / Math.Max(total, 1), 0d, 1d);
            if (holdFinal && scaled >= 1d)
            {
                return;
            }

            inner.Report(scaled, message);
        }
    }

    // The free-space reading the up-front refusal and the in-flight re-check share. An unprobeable
    // volume reads as long.MaxValue and never blocks a run: the reading is a pre-flight courtesy, and
    // the cross-volume mover verifies every copy and fails each item safely when the disk is full.
    // DriveInfo throws for a root that is not a drive letter, such as a UNC share reached through an
    // allowed root, and the reading can meet a transient IO error on an offline volume or be refused.
    private static long AvailableFreeSpace(string volume)
    {
        try
        {
            return new DriveInfo(volume).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return long.MaxValue;
        }
    }

    // Renames every selected id. One selection is one user action, so this call is its own operation
    // and everything it renames comes back from a single undo. An empty selection is a no-op that
    // still reports the final 1.0.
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

        var run = new RenameRun(
            kind, ids.Count, Guid.NewGuid().ToString("N"), saved, freeSpaceProbe);
        await RunRenameChunksAsync(run, ids.Chunk(ChunkEntities).ToAsyncEnumerable(), progress, ct);
    }

    // Renames every entity of one kind, walking its ids a page at a time through the same chunk the
    // selection path drives. totalEntities is a snapshot taken before the walk, so the fraction it
    // scales drifts from what the pages yield and the caller's final report lands the bar. The
    // cursor is the entity id, which a rename never changes, so the run's own writes can neither
    // skip a page nor repeat one. A cancellation between chunks leaves earlier chunks done and
    // undoable.
    internal Task<RunTally> RunKindAsync(
        RenameRun run, AllowedIds allowedIds, IJobProgress progress, CancellationToken ct)
        => RunRenameChunksAsync(
            run,
            EntityAccessGuard.AllowedPagesAsync(
                run.Kind,
                (after, token) => RunAsSystem.RunInSystemScopeAsync(
                    scopes,
                    services => services.GetRequiredService<IRenamerDataPort>()
                        .LoadEntityIdPageAsync(run.Kind, after, run.ChunkEntities, token)),
                allowedIds,
                ct),
            progress,
            ct);

    private async Task<RunTally> RunRenameChunksAsync(
        RenameRun run,
        IAsyncEnumerable<IReadOnlyList<int>> chunks,
        IJobProgress progress,
        CancellationToken ct)
    {
        // Resolved once for the run: an absent probe reads the real volume.
        var freeSpaceProbe = run.FreeSpaceProbe ?? AvailableFreeSpace;

        // Hoisted once for the whole run: the studio-id, tag-name and exact-path dictionaries and the
        // pre-parsed source-path regex set, so the resolver never re-walks or re-compiles them per
        // entity. An invalid user regex is caught at this build step and skipped with a log, so it can
        // never throw mid-match.
        var lookups = RouteLookups.From(run.Options, log);

        // The journal gets its own scope, and therefore its own DbContext, for the whole run: every
        // parallel worker of every chunk shares it because it mints each row's sequence number, and a
        // DbContext is not thread-safe, so it cannot ride on a worker's scope. Its writes need no
        // elevation because its two tables are extension-owned and carry none of CoveContext's
        // per-principal query filters.
        await using var journalScope = scopes.CreateAsyncScope();
        // Disposed here, not by its scope. Disposing writes the last rows, and Cove cannot save once the
        // scope is being disposed.
        await using var journal = journalScope.ServiceProvider.GetRequiredService<CoveRevertJournal>();

        int renamed = 0, skipped = 0, failed = 0, contested = 0, planSkipped = 0, entitiesDone = 0;
        string? shortfall = null;

        await foreach (var chunk in chunks.WithCancellation(ct))
        {
            // Checked between chunks as well as inside them, so a cancellation stops the run cleanly
            // with everything already renamed still renamed and still journalled.
            ct.ThrowIfCancellationRequested();

            var outcome = await RunRenameChunkAsync(
                run, chunk, lookups, journal, freeSpaceProbe,
                new SliceProgress(progress, entitiesDone, chunk.Count, run.TotalEntities), ct);

            renamed += outcome.Renamed;
            skipped += outcome.Skipped;
            failed += outcome.Failed;
            contested += outcome.ContestedFiles;
            planSkipped += outcome.PlanSkipped;
            entitiesDone += chunk.Count;

            if (outcome.Shortfall is not null)
            {
                shortfall = outcome.Shortfall;
                break;
            }
        }

        if (shortfall is not null)
        {
            // What the run did before it stopped stays done and stays undoable, so the message names it:
            // a bare refusal would read as though the whole run had been declined.
            progress.Report(
                1d,
                $"Refused: insufficient free space ({shortfall}). {renamed} file(s) renamed before the run stopped.{RefusedNote(contested)}");
        }
        else if (renamed == 0 && failed == 0 && skipped == contested)
        {
            progress.Report(1d, $"Nothing to rename.{RefusedNote(contested)}");
        }
        else
        {
            progress.Report(1d, $"Rename complete.{RefusedNote(contested)}");
        }

        return new RunTally(renamed, skipped + planSkipped, failed, shortfall);
    }

    // Both a selection and a whole-library walk run through here.
    //
    // Same-volume renames are bounded by SameVolumeConcurrency and cross-volume copies by
    // CrossVolumeConcurrency within one (source, destination) disk pair; the pairs run one after
    // another, so peak concurrency is one pair's bound and never the sum over pairs. Each worker
    // opens its own scope and resolves its own DbContext: a DbContext is not thread-safe and Cove
    // disables EF's thread-safety checks, so a shared one corrupts silently.
    private async Task<ChunkOutcome> RunRenameChunkAsync(
        RenameRun run,
        IReadOnlyList<int> ids,
        RouteLookups lookups,
        CoveRevertJournal journal,
        Func<string, long> freeSpaceProbe,
        SliceProgress progress,
        CancellationToken ct)
    {
        // A fresh run id per chunk, and the operation id constant across the run. An undo acts on the
        // operation, so however many batches a run opens, the user has one action to reverse.
        var runId = Guid.NewGuid().ToString("N");

        LogBatchStarted(runId, run.Kind, ids.Count);

        // The entities load before the first progress report, so this line is the only sign that a large
        // chunk has started planning.
        LogPlanningStarted(runId, run.Kind, ids.Count);

        // Planning reads only. It is sequential for deterministic preview ordering, it mutates nothing
        // the workers race, and it writes nothing at all, so a chunk refused below leaves the database
        // as it found it. One elevated span for the whole pass, not one per entity: the background
        // principal is anonymous, and an unelevated read returns zero rows with no error.
        var (planned, planSkipped) = await PlanChunkAsync(run, ids, lookups, runId, progress, ct);

        var (acting, contestedFiles) = await SelectUncontestedAsync(planned, runId, ct);

        // Refused before touching disk, and before any batch is opened, so a refused chunk opens no
        // journal batch. Same-volume moves are excluded from the projected bytes by the guard.
        var shortfall = FreeSpaceGuard.Shortfall(
            acting.Select(u => u.Move), run.Options.FreeSpaceHeadroomBytes, freeSpaceProbe);
        if (shortfall.Count > 0)
        {
            string detail = string.Join("; ",
                shortfall.Select(s => $"{s.Volume}: need {s.Needed} bytes, {s.Available} free"));
            LogBatchDone(runId, 0, contestedFiles, 0);
            return new ChunkOutcome(0, contestedFiles, 0, contestedFiles, planSkipped, detail);
        }

        // Nothing acts, so open no batch: a run that renames nothing leaves no zero-file operation for
        // the undo panel to describe.
        if (acting.Count == 0)
        {
            LogBatchDone(runId, 0, contestedFiles, 0);
            return new ChunkOutcome(0, contestedFiles, 0, contestedFiles, planSkipped, null);
        }

        // Resolve or create every distinct destination folder once, single-threaded, after the refusals
        // above: folder creation is persistent shared state, so it happens only for a chunk that will now
        // run, and never inside the parallel execution below. Each worker reads its move's destination id
        // from this map, so no two of them check-then-act on a shared Folder row. An in-place rename uses
        // the source folder id and needs no entry.
        var folderIdByPath = await ResolveDestinationFoldersAsync(acting, ct);

        // Exactly one batch, opened only once the chunk has acting work that fits.
        await journal.BeginBatchAsync(runId, run.OperationId, run.Kind, DateTime.UtcNow, ct);

        // Marks the planning/execution boundary in the log: the percentage now advances per completed
        // file, so a later stall is legible as "stuck partway through {Acting}", not as silence.
        LogPlanningDone(runId, acting.Count, ids.Count);

        // The partitions carry the units themselves, so every unit is scheduled exactly once whatever
        // its paths are.
        var partitions = FreeSpaceGuard.PartitionByPair(
            acting, u => (u.Move.OldFullPath, u.Move.NewFullPath));

        // Serializes every concurrent progress report. The workers call Report from many threads at once,
        // and nothing establishes that the host's sink is thread-safe - a host that appends to a list or
        // writes a SignalR message without its own lock could corrupt state or interleave messages. The
        // done counter advances under the same lock as its report: a count read outside it can reach the
        // sink after a larger one and step the bar backward.
        var progressGate = new object();

        int totalRenamed = 0, totalSkipped = contestedFiles, totalFailed = 0;
        int done = 0;
        int totalUnits = Math.Max(acting.Count, 1);

        async ValueTask RunUnitAsync(BatchUnit unit, CancellationToken token)
        {
            // Cross-volume only: re-check free space just before the copy, so a concurrent scanner that
            // shrank the destination since planning skips this item gracefully rather than filling the
            // disk. Same-volume moves consume ~no space and are excluded by the guard.
            var inFlight = FreeSpaceGuard.Shortfall([unit.Move], run.Options.FreeSpaceHeadroomBytes, freeSpaceProbe);
            if (inFlight.Count > 0)
            {
                Interlocked.Increment(ref totalSkipped);
                // A free-space refusal is neither a lock nor a collision, so it carries the dedicated
                // SkipNoSpace status and log output attributes a disk-full skip correctly.
                LogItemSkipped(runId, run.Kind, unit.EntityId, RenamerStatus.SkipNoSpace,
                    "skipped: destination volume dropped below free-space headroom in flight");
                CompleteUnit();
                return;
            }

            // Own scope per worker, so own DbContext, port and executor. The shared journal is passed in
            // and its writes are serialized. The executor classifies rather than throws, so a per-item
            // fault is a skip or a failure recorded below and only a genuine cancellation propagates.
            //
            // The move is logged before it runs, at Debug: a cross-volume copy of a large file can take
            // many seconds, and at that level the gap names its file. The cross-volume flag and the size
            // come from the already-known move tuple, so this costs no extra IO.
            bool crossVolume = !VolumeClassifier.SameVolume(unit.Move.OldFullPath, unit.Move.NewFullPath);
            long sizeMb = unit.Move.SizeBytes / (1024 * 1024);
            int doneNow = Volatile.Read(ref done);
            LogItemStarting(runId, doneNow, totalUnits, run.Kind, unit.EntityId,
                crossVolume, sizeMb, unit.Move.OldFullPath);

            var result = await RunAsSystem.RunInSystemScopeAsync(scopes, services =>
            {
                var exec = new RenamerExecutor(
                    services.GetRequiredService<IRenamerDataPort>(), eventBus, journal, runId);
                return exec.ExecuteAsync(unit.Plan, run.Options, folderIdByPath, token);
            });
            LogBatchItem(runId, run.Kind, unit.EntityId, result);

            Interlocked.Add(ref totalRenamed, result.Renamed.Count);
            Interlocked.Add(ref totalSkipped, result.Skipped.Count);
            Interlocked.Add(ref totalFailed, result.Failed.Count);

            CompleteUnit();
        }

        void CompleteUnit()
        {
            // Execution owns the second half of the chunk's bar: its own [0,1] completion fraction maps
            // into [PlanningProgressShare, 1.0], so it picks up where planning left off. A message-less
            // report keeps the host's own phase label.
            lock (progressGate)
            {
                done++;
                double percent = (double)done / totalUnits;
                progress.Report(PlanningProgressShare + percent * (1d - PlanningProgressShare));
            }
        }

        foreach (var (pair, pairUnits) in partitions)
        {
            ct.ThrowIfCancellationRequested();

            // The same-volume group is bounded by SameVolumeConcurrency, a pressure bound and not a space
            // guard, since same-drive moves are instant metadata renames. A value <= 0 means unbounded and
            // maps to Parallel's -1 sentinel. Each cross-volume (source,destination) pair is bounded by
            // the configured per-pair concurrency.
            int sameVolumeDegree = run.Options.SameVolumeConcurrency > 0 ? run.Options.SameVolumeConcurrency : -1;
            int degree = pair == FreeSpaceGuard.SameVolumePair
                ? sameVolumeDegree
                : run.Options.CrossVolumeConcurrency;
            await Parallel.ForEachAsync(pairUnits,
                new ParallelOptions { MaxDegreeOfParallelism = degree, CancellationToken = ct },
                RunUnitAsync);
        }

        LogBatchDone(runId, totalRenamed, totalSkipped, totalFailed);
        return new ChunkOutcome(totalRenamed, totalSkipped, totalFailed, contestedFiles, planSkipped, null);
    }

    private Task<(List<BatchUnit> Units, int Skipped)> PlanChunkAsync(
        RenameRun run,
        IReadOnlyList<int> ids,
        RouteLookups lookups,
        string runId,
        SliceProgress progress,
        CancellationToken ct)
    {
        return RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            var units = new List<BatchUnit>();
            int skipped = 0;
            var port = services.GetRequiredService<IRenamerDataPort>();
            var planner = services.GetRequiredService<RenamerPlanner>();

            // The chunk's entities in one bounded set of round-trips. The walk below still follows the
            // caller's id order, so the units do not depend on what the database returned first. An id
            // naming an entity the load did not return vanished between the id list and this read, and
            // contributes nothing.
            var loaded = await port.LoadEntitiesAsync(run.Kind, ids, ct);
            var byId = new Dictionary<int, RenamerEntity>(loaded.Count);
            foreach (var entity in loaded)
            {
                byId[entity.EntityId] = entity;
            }

            var claimedTargets = new HashSet<string>(PathOps.PathComparer);
            int planIndex = 0;
            foreach (var id in ids)
            {
                ct.ThrowIfCancellationRequested();

                int actingThisItem = 0;
                if (byId.TryGetValue(id, out var entity))
                {
                    var plan = await planner.PlanLoadedEntity(entity, run.Options, lookups, ct, claimedTargets);

                    // File sizes for the free-space sum live on the loaded entity's files, not on the
                    // plan item, so they are read off the entity the plan was built from.
                    var sizeByFileId = entity.Files.ToDictionary(f => f.FileId, f => f.SizeBytes);

                    actingThisItem = AddActingUnits(plan, sizeByFileId, units, ref skipped);
                }

                LogItemPlanned(runId, ++planIndex, ids.Count, id, actingThisItem);
                progress.Report(
                    (double)planIndex / ids.Count * PlanningProgressShare,
                    $"Planning {planIndex}/{ids.Count}...");
            }

            return (units, skipped);
        });
    }

    // Returns how many of the plan's items act. An item that needs attention counts into skipped.
    private static int AddActingUnits(
        RenamerPlan plan, Dictionary<int, long> sizeByFileId, List<BatchUnit> units, ref int skipped)
    {
        int acting = 0;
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

            acting++;
            long size = sizeByFileId.GetValueOrDefault(item.FileId);
            // Each worker is handed a single-file plan so the executor acts on exactly this
            // file; the parent entity id rides the unit for logging.
            var unitPlan = new RenamerPlan(plan.EntityId, plan.Kind, [item]);
            units.Add(new BatchUnit(plan.EntityId, unitPlan,
                (item.OldFullPath, item.NewFullPath, size)));
        }

        return acting;
    }

    private async Task<(List<BatchUnit> Acting, int ContestedFiles)> SelectUncontestedAsync(
        List<BatchUnit> planned, string runId, CancellationToken ct)
    {
        // One acting unit per source file. Naming the same entity twice in one request plans its files
        // twice, and both units are then the same work, so the file is scheduled once.
        //
        // Grouped by the slice's file-identity rule, which ignores case on Windows and macOS. On a
        // volume formatted case-sensitive there, two rows differing only in case are two files and both
        // are refused: the refusal is recoverable by hand, while renaming one row's file out from under
        // another's is not.
        var bySourcePath = planned
            .GroupBy(u => PathOps.NormalizeSlash(u.Move.OldFullPath), PathOps.PathComparer)
            .ToList();

        // Two different file rows naming one source path is database state a rename cannot arbitrate:
        // acting on either moves the file the other row also claims. Every row of such a group is
        // refused and named in the log, so the anomaly is reported rather than half-applied. The
        // database answers this, because the twin row can sit in another chunk or under another kind,
        // where a grouping over what was just planned cannot see it.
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

    // The refusal has to reach the job's own message: its files rename nothing and produce no per-item
    // result, so a log line is the only other place it appears.
    private static string RefusedNote(int contestedFiles) =>
        contestedFiles > 0
            ? $" {contestedFiles} file(s) refused: more than one record names the same file."
            : "";

    // Logs one entity's per-file outcomes with their paths, so a maintainer can audit what moved and
    // revert from the log.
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

    // A renamed item can carry a warning for work that failed after the save committed: an unwritten
    // undo row, an unpublished event, a source folder left behind.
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

    // The one trace of a refused source-path claim: the rename cannot tell which of the rows owns the
    // file, so it moves none of them and names the path a maintainer has to reconcile.
    [LoggerMessage(
        EventId = 1009, Level = LogLevel.Warning,
        Message = "[Renamer] batch {RunId}: {Claims} file rows name the source path '{Path}', so none of them renamed")]
    private partial void LogContestedSourcePath(string runId, string path, int claims);

    // Logged before a move runs: a cross-volume move is a full copy, verify and delete that can take
    // many seconds for a large file, while a same-volume rename is near-instant. At Debug, so a
    // rename writes one line per file at Cove's default level.
    [LoggerMessage(
        EventId = 1008, Level = LogLevel.Debug,
        Message = "[Renamer] batch {RunId}: {Done}/{Total} starting {Kind} id={EntityId} (crossVolume={CrossVolume}, {SizeMb} MB) '{Old}'")]
    [SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters",
        Justification = "Each parameter is one placeholder of the structured log message.")]
    private partial void LogItemStarting(
        string runId, int done, int total, RenamerFileKind kind, int entityId, bool crossVolume, long sizeMb, string old);
}
