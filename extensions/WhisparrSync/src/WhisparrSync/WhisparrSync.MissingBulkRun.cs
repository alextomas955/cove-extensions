using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Adding;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Missing;
using WhisparrSync.Scene;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;
using JobUnitOutcome = Cove.Core.Interfaces.JobUnitOutcome;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private sealed class MissingSelectionJob(
        WhisparrSync owner, IServiceProvider services, SetupRecheck setup)
    {
        internal async Task RunAsync(MissingBulkBatch batch, CoreJobProgress progress, CancellationToken ct)
        {
            var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
            if (refused is not null)
            {
                throw RunReport.NothingDone(SetupGate.NothingChangedSentence + " " + refused, progress);
            }

            await (batch.Verb == MissingBulkVerb.Search
                    ? SearchAsync(batch, checkedAddress, progress, ct)
                    : MarkAsync(batch, checkedAddress, progress, ct))
                .ConfigureAwait(false);
        }

        private async Task MarkAsync(
            MissingBulkBatch batch, string? checkedAddress, CoreJobProgress progress, CancellationToken ct)
        {
            MissingBulkRun run;
            try
            {
                run = await MissingBulkJob
                    .RunAsync(
                        runCt => ComposeSelectionMarkAsync(batch, checkedAddress, runCt),
                        _ => Task.FromResult<IReadOnlyList<string>?>(batch.ProviderSceneIds),
                        progress,
                        ct)
                    .ConfigureAwait(false);
            }
            finally
            {
                // The run wrote to the instance, so what the catalogue held describes a state that has
                // moved. Left held, the page read after this run draws the flags from before it and the
                // reader sees their own gesture do nothing. A run that threw may have written first.
                services.GetRequiredService<InstanceCatalogueCache>().Forget();
            }

            new RunReport(MissingBulkJob.SummaryOf(run, batch.Verb), run.Ending)
            {
                NothingWorked = run.NothingWorked,
            }.End(progress, ct);
        }

        // A run that sent nothing because Whisparr did not answer or declined is a failed one, and the
        // reader is told why. A stop propagates as a cancellation.
        //
        // A search Whisparr took and did not confirm is a failed unit for each scene: a scene reported as
        // done is one Cove knows is being searched for.
        private async Task SearchAsync(
            MissingBulkBatch batch, string? checkedAddress, CoreJobProgress progress, CancellationToken ct)
        {
            MissingBulkSearchRun run;
            try
            {
                run = await SearchSelectionAsync(batch, checkedAddress, ct).ConfigureAwait(false);
            }
            catch (SearchCancelledException)
            {
                progress.SetSummary(SummaryCounts.CancelledBehindASearch);
                throw;
            }

            // One command carried every scene, so the units are reported from its one answer.
            if (run.Outcome is not (MissingBulkSearchOutcome.NotStarted
                or MissingBulkSearchOutcome.ScenesNotRead))
            {
                var named = run.Outcome is MissingBulkSearchOutcome.Unconfirmed
                    ? JobUnitOutcome.Failed
                    : JobUnitOutcome.Succeeded;
                var rest = run.Outcome is MissingBulkSearchOutcome.NotReached or MissingBulkSearchOutcome.Declined
                    ? JobUnitOutcome.Failed
                    : JobUnitOutcome.Skipped;
                List<string> selected = [.. batch.ProviderSceneIds.Distinct(StringComparer.Ordinal)];
                progress.DeclareUnitCount(selected.Count);
                foreach (var scene in selected)
                {
                    using var unit = progress.StartUnit(scene);
                    unit.Complete(run.Searched.Contains(scene) ? named : rest);
                }
            }

            new RunReport(MissingBulkSearch.SummaryOf(run))
            {
                NothingWorked = run.Outcome is MissingBulkSearchOutcome.NotStarted
                    or MissingBulkSearchOutcome.ScenesNotRead
                    or MissingBulkSearchOutcome.NotReached
                    or MissingBulkSearchOutcome.Declined,
            }.End(progress, ct);
        }

        // Whisparr would monitor a scene on its exclusion list and download it, so a monitoring run
        // leaves out the selected scenes the list names. A list not read whole cannot say a scene is not
        // on it, so the run marks none.
        private async Task<SceneMarking> ComposeSelectionMarkAsync(
            MissingBulkBatch batch, string? checkedAddress, CancellationToken runCt)
        {
            if (await ResolveTargetAsync(WhisparrAccess.ForRun(services, checkedAddress), runCt)
                    .ConfigureAwait(false) is not { } target)
            {
                return SceneMarking.NotStarted(MonitorRefusalKind.NotConfigured);
            }

            var marking = await owner.ComposeSceneMarkAsync(
                    batch.Kind, batch.CoveId, batch.Verb, target, services, runCt)
                .ConfigureAwait(false);
            if (marking.Mark is not { } mark || batch.Verb != MissingBulkVerb.Monitor)
            {
                return marking;
            }

            var exclusions = await owner.ReadExclusionsAsync(target, batch.ProviderSceneIds, runCt)
                .ConfigureAwait(false);
            if (!exclusions.ReadCompleted)
            {
                return SceneMarking.ScenesNotRead;
            }

            return marking with
            {
                Mark = (providerSceneId, markCt) => exclusions.Excluded.Contains(providerSceneId)
                    ? Task.FromResult(SceneRegistration.Excluded)
                    : mark(providerSceneId, markCt),
            };
        }

        // The command names the instance's own scene ids, and the selection carries the provider's, so
        // the entity's catalogue is read once to translate them. One command carries every scene, so each
        // is searched once. A scene the instance holds no row for has no id to name and is counted apart.
        // So is a scene on the exclusion list, which Whisparr would search for and download.
        private async Task<MissingBulkSearchRun> SearchSelectionAsync(
            MissingBulkBatch batch, string? checkedAddress, CancellationToken ct)
        {
            List<string> selected = [.. batch.ProviderSceneIds.Distinct(StringComparer.Ordinal)];

            if (await ResolveTargetAsync(WhisparrAccess.ForRun(services, checkedAddress), ct)
                    .ConfigureAwait(false) is not { } target)
            {
                return MissingBulkSearchRun.NotStarted(MonitorRefusalKind.NotConfigured);
            }

            if (target.Source is not { } source)
            {
                return MissingBulkSearchRun.NotStarted(target.SourceRefusal);
            }

            var (rows, refusal) = await owner.ReadHeldRowsAsync(
                    batch.Kind, batch.CoveId, source, target, services, ct)
                .ConfigureAwait(false);
            if (rows is null)
            {
                return refusal switch
                {
                    WhisparrCatalogueRefusal.EntityNotHeld => new MissingBulkSearchRun(
                        MissingBulkSearchOutcome.NothingToSearch, [], selected.Count),
                    WhisparrCatalogueRefusal.TooLargeToRead
                        => MissingBulkSearchRun.NotStarted(MonitorRefusalKind.AnswerTooLargeToRead),
                    _ => new MissingBulkSearchRun(MissingBulkSearchOutcome.ScenesNotRead, []),
                };
            }

            var exclusions = await owner.ReadExclusionsAsync(target, selected, ct).ConfigureAwait(false);
            if (!exclusions.ReadCompleted)
            {
                return new MissingBulkSearchRun(MissingBulkSearchOutcome.ScenesNotRead, []);
            }

            List<string> known = [.. selected.Where(rows.ContainsKey)];
            List<string> held = [.. known.Where(
                providerSceneId => !exclusions.Excluded.Contains(providerSceneId))];
            var withoutAnEntry = selected.Count - known.Count;
            var excluded = known.Count - held.Count;
            if (held.Count == 0)
            {
                return new MissingBulkSearchRun(
                    MissingBulkSearchOutcome.NothingToSearch, [], withoutAnEntry, excluded);
            }

            List<int> named = [.. held.Select(providerSceneId => rows[providerSceneId].InstanceSceneId).OfType<int>()];
            return await SearchScenesConfirmedAsync(target, named, owner._log, ct).ConfigureAwait(false) switch
            {
                SceneSearchOutcome.Confirmed => new MissingBulkSearchRun(
                    MissingBulkSearchOutcome.Searching, held, withoutAnEntry, excluded),
                SceneSearchOutcome.Unconfirmed => new MissingBulkSearchRun(
                    MissingBulkSearchOutcome.Unconfirmed, held, withoutAnEntry, excluded),
                SceneSearchOutcome.DidNotReach
                    => new MissingBulkSearchRun(MissingBulkSearchOutcome.NotReached, []),
                _ => new MissingBulkSearchRun(MissingBulkSearchOutcome.Declined, []),
            };
        }
    }

    private async Task<SceneExclusionReading> ReadExclusionsAsync(
        MonitoringTarget target, IReadOnlyCollection<string> providerSceneIds, CancellationToken ct)
        => await ContainedAsync(
                () => target.Instance.ReduceExclusionsAsync(providerSceneIds, ct), target, _log, ct)
            .ConfigureAwait(false)
            ?? SceneExclusionReading.DidNotComplete;
}
