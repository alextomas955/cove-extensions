using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Cancellation is rethrown after the summary is written, so the host classifies the run as
    // cancelled while the reader is still told what it managed to mark. A run that marked no
    // scene because it failed throws for the same reason, behind the cancellation so a stop stays a stop.
    //
    // The run can start long after the request the setup gate let through, so setup is read again.
    private async Task RunMissingBulkAsync(
        MissingBulkBatch batch,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var (refused, checkedAddress) = await RecheckSetupAsync(scopes, ct).ConfigureAwait(false);
        if (refused is not null)
        {
            throw NothingDone(SetupGate.NothingChangedSentence + " " + refused, progress);
        }

        if (batch.Verb == MissingBulkVerb.Search)
        {
            await RunMissingBulkSearchAsync(batch, checkedAddress, scopes, progress, ct).ConfigureAwait(false);
            return;
        }

        MissingBulkRun run;
        try
        {
            run = await MissingBulkJob
                .RunAsync(
                    batch,
                    scopes,
                    (services, runCt) => ComposeSelectionMarkAsync(
                        batch, checkedAddress, services, runCt),
                    progress,
                    ct)
                .ConfigureAwait(false);
        }
        finally
        {
            // The run wrote to the instance, so what the catalogue held describes a state that has
            // moved. Left held, the page read after this run draws the flags from before it and the
            // reader sees their own gesture do nothing. A run that threw may have written first.
            ForgetHeldCatalogue(scopes);
        }

        var summary = MissingBulkJob.SummaryOf(run, batch.Verb);
        progress.SetSummary(summary);
        ct.ThrowIfCancellationRequested();

        if (run.Outcome == MissingBulkRunOutcome.StoppedAnswering)
        {
            throw new WhisparrStoppedAnsweringException();
        }

        if (run.Outcome is MissingBulkRunOutcome.EverySceneFailed
            or MissingBulkRunOutcome.NotStarted
            or MissingBulkRunOutcome.ScenesNotRead)
        {
            throw new InvalidOperationException(summary);
        }
    }

    // Whisparr would monitor a scene on its exclusion list and download it, so a monitoring run
    // leaves out the selected scenes the list names. A list not read whole cannot say a scene is not
    // on it, so the run marks none.
    private async Task<SceneMarking> ComposeSelectionMarkAsync(
        MissingBulkBatch batch,
        string? checkedAddress,
        IServiceProvider services,
        CancellationToken runCt)
    {
        if (await ResolveTargetAsync(WhisparrAccess.ForRun(services, checkedAddress), runCt)
                .ConfigureAwait(false) is not { } target)
        {
            return SceneMarking.NotStarted(MonitorRefusalKind.NotConfigured);
        }

        var marking = await ComposeSceneMarkAsync(
                batch.Kind, batch.CoveId, batch.Verb, target, services, runCt)
            .ConfigureAwait(false);
        if (marking.Mark is not { } mark || batch.Verb != MissingBulkVerb.Monitor)
        {
            return marking;
        }

        var exclusions = await ReadExclusionsAsync(target, batch.ProviderSceneIds, runCt)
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

    private Task<SceneExclusionReading> ReadExclusionsAsync(
        MonitoringTarget target, IReadOnlyCollection<string> providerSceneIds, CancellationToken ct)
        => ContainedAsync(
            () => target.Instance.ReduceExclusionsAsync(providerSceneIds, ct),
            target,
            SceneExclusionReading.DidNotComplete,
            _log,
            ct);
}
