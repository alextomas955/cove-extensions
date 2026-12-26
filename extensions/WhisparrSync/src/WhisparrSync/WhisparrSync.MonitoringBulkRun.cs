using System.Diagnostics;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
// The SDK declares a job-progress interface of its own, and the one the host's job service hands a
// work delegate is the core's. An unqualified reference compiles and means the other one.
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private sealed class MonitorSelectionJob(
        WhisparrSync owner, IServiceProvider services, SetupRecheck setup, SelectionRun selection)
    {
        internal async Task RunAsync(MonitorBulkBatch batch, CoreJobProgress progress, CancellationToken ct)
        {
            var (setupRefusal, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
            if (setupRefusal is not null)
            {
                throw RunReport.NothingDone(SetupGate.NothingChangedSentence + " " + setupRefusal, progress);
            }

            var acting = new BulkVerbs(owner, batch, services, checkedAddress, progress);
            var run = await selection.RunAsync(acting.Selection, progress, ct).ConfigureAwait(false);
            if (run.Ending is RunEnding.Reached)
            {
                await acting.Linking.LinkMonitoredAsync(acting.Target, setup, ct)
                    .ConfigureAwait(false);
            }

            // The instance the run reached, which is null when nothing resolved. With no instance there
            // are no readings to file.
            if (acting.Target is not null)
            {
                await OutboundRefusalProjector.RecordAsync(
                        services.GetRequiredService<IExtensionServiceScopeFactory>(),
                        acting.Linking.AddressRefusals)
                    .ConfigureAwait(false);
            }

            // Every entity's own unit closed with its monitoring, so a later step needs its own.
            new RunReport(
                SummaryOf(run, batch, acting),
                acting.Linking.StoppedAnswering ? RunEnding.StoppedAnswering : run.Ending)
            {
                Unfinished = acting.Linking.LeftWorkUndone,
                NothingWorked = run.EveryOneFailed,
            }.End(progress, ct);
        }

        private static string SummaryOf(SelectionCounts run, MonitorBulkBatch batch, BulkVerbs acting)
        {
            if (acting.CancelledBehindASearch)
            {
                return SummaryCounts.CancelledBehindASearch;
            }

            var summary = acting.Linking.NotLinkedBecause is { } refused
                ? MonitoringBulkJob.SummaryOf(run, batch.Kind, batch.Verb, acting.AlreadyInThatState)
                    + " " + NothingLinkedSentence(acting.Linking.MarksListed) + " " + refused
                : MonitoringBulkJob.SummaryOf(
                    run, batch.Kind, batch.Verb, acting.AlreadyInThatState, acting.Linking.Summary);
            if (acting.GoneQualityProfile is { } gone)
            {
                summary += " " + RunRefusal.SentenceFor(
                    new Refusal(MonitorRefusalKind.ChosenQualityProfileGone, gone));
            }

            if (acting.Linking.Marking is { } marked)
            {
                summary += " " + MissingBulkJob.SummaryAfterItsEntities(marked);
                if (acting.Linking.ListsNotRead
                    && marked.Outcome
                        is not (MissingBulkRunOutcome.ScenesNotRead or MissingBulkRunOutcome.NotStarted))
                {
                    summary += " Some scene lists could not be read.";
                }
            }

            return acting.Linking.MarkingRefusal is { } markingRefused
                ? summary + " " + markingRefused
                : summary;
        }
    }

    // One selection under one verb. Held as a type rather than as closures over the run, so the
    // target read once for the batch and the linking accumulated across it have an owner.
    private sealed class BulkVerbs(
        WhisparrSync owner,
        MonitorBulkBatch batch,
        IServiceProvider services,
        string? checkedAddress,
        CoreJobProgress progress)
    {
        // The instance's own ids of the selected entities it holds, for the one search command.
        private readonly List<int> _named = [];

        // Resolved on the first entity, and kept for the rest.
        internal WhisparrTarget? Target { get; private set; }

        internal BulkLinking Linking { get; } = new(batch.Kind, owner, services, progress);

        // The chosen profile an add named that the instance no longer has, or null where every add
        // could be composed. Each entity's unit carries only its own outcome.
        internal string? GoneQualityProfile { get; private set; }

        internal bool CancelledBehindASearch { get; private set; }

        // Entities that needed no change, which their units report as succeeded.
        internal int AlreadyInThatState { get; private set; }

        // The search command on the instance takes an id array, so the whole selection is one call.
        // Every other verb is one call per entity.
        internal Selection<MonitorRefusalKind> Selection
            => new()
            {
                Ids = batch.EntityIds,
                EntityKind = EntityReach.CoveKindOf(batch.Kind),
                ReadPermission = EntityReach.ReadPermissionOf(batch.Kind),
                Caller = batch.Caller,
                Act = batch.Verb == MonitorBulkVerb.SearchAllMonitored ? NameOneAsync : ActOnOneAsync,
                Together = SearchNamedAsync,
                Unreached = MonitorRefusalKind.CallerMayNotReachThisEntity,
                Settle = MonitoringBulkJob.UnitOutcomeFor,
            };

        private async Task<WhisparrTarget?> TargetAsync(CancellationToken ct)
            => Target ??= await services.GetRequiredService<WhisparrTargets>()
                .ResolveForRunAsync(checkedAddress, ct)
                .ConfigureAwait(false);

        // An entity the instance does not hold is reported and not sent: the command fails outright on
        // the first id the instance does not hold, so it would cost every other entity its search.
        private async Task<MonitorRefusalKind?> NameOneAsync(int coveId, CancellationToken entityCt)
        {
            if (await TargetAsync(entityCt).ConfigureAwait(false) is not { } resolved)
            {
                return MonitorRefusalKind.NotConfigured;
            }

            resolved.Unanswered.ThrowIfStopped();

            var reading = await ReadHeldEntityAsync(
                batch.Kind,
                coveId,
                resolved,
                services.GetRequiredService<EntityIdentityPort>(),
                entityCt).ConfigureAwait(false);
            if (reading.Value is not { } held)
            {
                return reading.Refusal.Kind;
            }

            _named.Add(held.EntityId);
            return null;
        }

        // The instance answers the command, not the ids inside it, so its one answer is every named
        // entity's outcome.
        private async Task<MonitorRefusalKind> SearchNamedAsync(CancellationToken runCt)
        {
            if (await TargetAsync(runCt).ConfigureAwait(false) is not { } resolved)
            {
                return MonitorRefusalKind.NotConfigured;
            }

            runCt.ThrowIfCancellationRequested();
            try
            {
                return Refusal.OfWrite(resolved.Counted(
                    await resolved.Instance.SearchMonitoredAsync(batch.Kind, _named, runCt)
                        .ConfigureAwait(false)));
            }
            catch (OperationCanceledException) when (runCt.IsCancellationRequested)
            {
                CancelledBehindASearch = true;
                throw;
            }
        }

        private async Task<MonitorRefusalKind?> ActOnOneAsync(int coveId, CancellationToken entityCt)
        {
            if (await TargetAsync(entityCt).ConfigureAwait(false) is not { } resolved)
            {
                return MonitorRefusalKind.NotConfigured;
            }

            resolved.Unanswered.ThrowIfStopped();

            var (view, listedScenesUnmarked, alreadyInThatState) =
                await ActOnResolvedAsync(coveId, resolved, entityCt).ConfigureAwait(false);

            // The single-entity route answers this as the entity's state. In a selection it is an
            // entity the run could not act on.
            if (view is { Refusal: MonitorRefusalKind.None, Present: false })
            {
                return MonitorRefusalKind.InstanceHoldsNoSuchEntity;
            }

            if (alreadyInThatState)
            {
                AlreadyInThatState++;
            }

            GoneQualityProfile = view.GoneQualityProfile ?? GoneQualityProfile;

            if (batch.Verb == MonitorBulkVerb.Monitor
                && view is { Refusal: MonitorRefusalKind.None, Monitored: true })
            {
                Linking.Monitored(coveId, listedScenesUnmarked);
            }

            return view.Refusal;
        }

        // The same path the single-entity route takes, so a selection cannot behave differently from
        // a click. A refusal is answered per entity there rather than failing the batch.
        private async Task<MonitorResolution> ActOnResolvedAsync(
            int coveId, WhisparrTarget resolved, CancellationToken entityCt)
        {
            var identities = services.GetRequiredService<EntityIdentityPort>();
            var entity = new MonitoredEntity(batch.Kind, coveId);

            return batch.Verb switch
            {
                MonitorBulkVerb.Monitor => await MonitorResolvedAsync(
                    entity,
                    resolved,
                    identities,
                    batch.Scope ?? MonitorScope.FutureScenes,
                    addCt => services.GetRequiredService<AddDefaultsResolver>()
                        .ForEntityInRunAsync(resolved, entity, addCt),
                    entityCt).ConfigureAwait(false),
                MonitorBulkVerb.Unmonitor => await UnmonitorResolvedAsync(
                    batch.Kind, coveId, resolved, identities, entityCt).ConfigureAwait(false),
                MonitorBulkVerb.SearchAllMonitored
                    => throw new InvalidOperationException("One command searches the whole selection."),
                _ => throw new UnreachableException(),
            };
        }
    }

    // The linking half of a bulk run, run in the same job rather than enqueued per entity, so one
    // gesture stays one run. It starts once every entity in the selection is monitored: each entity
    // waits for the instance's catalogue read of it, as a click does, and linking an entity before
    // monitoring the next would hold every later entity off the instance until that read ended.
    //
    // The refusals are keyed by library root, not per entity: a per-entity list would grow with the
    // selection, and every entity under one root reaches the same reason. The monitored ids are
    // bounded by the selection.
    private sealed class BulkLinking(
        WhisparrEntityKind kind, WhisparrSync owner, IServiceProvider services, CoreJobProgress progress)
    {
        private readonly LinkTally _tally = new();

        private readonly List<int> _monitored = [];

        private readonly List<int> _unmarked = [];

        private bool _aimed;

        internal IReadOnlyList<FolderAddressRefusal> AddressRefusals
            => _tally.Total.AddressRefusals ?? [];

        // Null where no instance was reached to aim at, which the summary states as an absence
        // rather than as a run that linked nothing.
        internal ReflectOwnedRun? Summary => _aimed ? _tally.Total : null;

        // Why the linking step ended before its first file: the setup is incomplete, or the job was
        // cancelled.
        internal string? NotLinkedBecause { get; private set; }

        // Why the listed scenes were not all marked, where the files are linked already.
        internal string? MarkingRefusal { get; private set; }

        // The setup stopped the step, a file could not be linked, or a listed scene stayed unmarked.
        internal bool LeftWorkUndone
            => NotLinkedBecause is not null
                || MarkingRefusal is not null
                || _tally.Total.LeftFilesUnlinked
                || ListsNotRead
                || Marking is { Failed: > 0 };

        // Some entity was monitored with the scenes the instance already listed left unmonitored.
        internal bool MarksListed => _unmarked.Count > 0;

        internal bool StoppedAnswering
            => _tally.Total.Ending is RunEnding.StoppedAnswering
                || Marking?.Ending is RunEnding.StoppedAnswering;

        // Null where no entity had a listed scene to mark.
        internal MissingBulkRun? Marking { get; private set; }

        // Held apart because Marking sums the runs, and a run that read no list adds nothing to it.
        internal bool ListsNotRead { get; private set; }

        internal void Monitored(int coveId, bool listedScenesUnmarked)
        {
            _monitored.Add(coveId);
            if (listedScenesUnmarked)
            {
                _unmarked.Add(coveId);
            }
        }

        internal async Task LinkMonitoredAsync(
            WhisparrTarget? resolved, SetupRecheck setup, CancellationToken ct)
        {
            if (resolved is null || _monitored.Count == 0)
            {
                return;
            }

            try
            {
                NotLinkedBecause = await SetupRefusalAsync(resolved, setup, ct).ConfigureAwait(false);
                if (NotLinkedBecause is not null)
                {
                    return;
                }

                var aimed = owner.LinkAimingFor(resolved, services, NothingLinkedSentence(MarksListed));
                _aimed = true;

                foreach (var coveId in _monitored.TakeWhile(_ => !StoppedAnswering))
                {
                    ct.ThrowIfCancellationRequested();
                    _tally.Add(await ReflectOwnedJob
                        .RunAsync(services, aimed, kind, coveId, progress, ct)
                        .ConfigureAwait(false));
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested && !_aimed)
            {
                NotLinkedBecause = SummaryCounts.JobWasCancelled;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                _tally.Add(ReflectOwnedJob.Untaken with { Ending = RunEnding.Cancelled });
            }

            if (NotLinkedBecause is null && _tally.Total.Ending is RunEnding.Reached)
            {
                try
                {
                    await MarkUnmarkedAsync(resolved.Binding.BaseAddress.ToString(), ct).ConfigureAwait(false);
                }
                catch (ConnectionChangedException changed)
                {
                    MarkingRefusal = changed.Message;
                }
            }
        }

        // The instance's settings are read again here, once for the batch: monitoring every entity can
        // take long enough for one of them to change.
        private static async Task<string?> SetupRefusalAsync(
            WhisparrTarget resolved, SetupRecheck setup, CancellationToken ct)
        {
            var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
            if (refused is not null)
            {
                return refused;
            }

            return WhisparrBinding.IsSameAddress(checkedAddress, resolved.Binding.BaseAddress.ToString())
                ? null
                : ConnectionChangedException.Reason;
        }

        // One reason is stated beside the sum, so two different ones leave none.
        private static Refusal ReasonFor(MissingBulkRun before, MissingBulkRun run)
            => (before.NotAdded, run.NotAdded) switch
            {
                (0, _) => run.Refusal,
                (_, 0) => before.Refusal,
                _ => before.Refusal == run.Refusal ? run.Refusal : default,
            };

        // After every entity is linked, for the reason linking waits for every monitor.
        private async Task MarkUnmarkedAsync(string checkedAddress, CancellationToken ct)
        {
            foreach (var coveId in _unmarked)
            {
                var run = await owner
                    .MarkListedScenesAsync(
                        new MissingMonitorAllBatch(kind, coveId, TitleSearch: null, Filters: null),
                        checkedAddress,
                        services,
                        progress: null,
                        ct)
                    .ConfigureAwait(false);
                if (run.Outcome == MissingBulkRunOutcome.NothingToMark)
                {
                    continue;
                }

                ListsNotRead |= run.Outcome
                    is MissingBulkRunOutcome.ScenesNotRead or MissingBulkRunOutcome.NotStarted;
                var outcome = run.Ending is RunEnding.Reached
                    ? MissingBulkRunOutcome.Completed
                    : run.Outcome;
                Marking = Marking is { } before
                    ? new MissingBulkRun(
                        outcome,
                        before.Marked + run.Marked,
                        before.AlreadyHeld + run.AlreadyHeld,
                        before.Refused + run.Refused,
                        Unanswered: before.Unanswered + run.Unanswered,
                        NotHeld: before.NotHeld + run.NotHeld,
                        NotAdded: before.NotAdded + run.NotAdded,
                        Refusal: ReasonFor(before, run))
                    : run;

                if (run.Ending is not RunEnding.Reached)
                {
                    return;
                }
            }
        }
    }
}
