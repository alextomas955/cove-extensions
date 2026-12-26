using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Adding;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // The scenes are added unmonitored, so the run links their files in the same job: an owned
    // scene Whisparr holds with no file reads as missing. Cancellation is rethrown after the summary
    // is written, so the host classifies the run as cancelled while the reader is still told what
    // it managed to add and link. A run whose every scene failed throws for the same reason, behind
    // the cancellation so a stop stays a stop. The scenes have no unit of their own, so one failed unit
    // stands for all the work left undone.
    private async Task RunAddAllMissingAsync(
        WhisparrEntityKind kind,
        int coveId,
        IExtensionServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var (notReady, checkedAddress) = await RecheckSetupAsync(scopes, ct).ConfigureAwait(false);
        if (notReady is not null)
        {
            throw NothingDone(SetupGate.NothingChangedSentence + " " + notReady, progress);
        }

        var added = await AddAllMissingJob.RunAsync(kind, coveId, scopes, AddAimAsync, ct)
            .ConfigureAwait(false);
        var summary = AddAllMissingJob.SummaryOf(added);

        var stoppedAnswering = added.Outcome == AddAllMissingRunOutcome.StoppedAnswering;
        var leftWorkUndone = added.Failed > 0;
        if (added.Outcome == AddAllMissingRunOutcome.Completed)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                summary += " " + await LinkAddedAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                progress.SetSummary(AddAllMissingJob.SummaryOf(
                    added with { Outcome = AddAllMissingRunOutcome.Cancelled }));
                throw;
            }
            catch (Exception failure)
                when (failure is InvalidOperationException or ConnectionChangedException)
            {
                progress.SetSummary(summary + " " + failure.Message);
                throw;
            }
        }

        if (leftWorkUndone)
        {
            ReflectOwnedJob.ReportUnfinished(progress);
        }

        progress.SetSummary(summary);
        ct.ThrowIfCancellationRequested();

        if (stoppedAnswering)
        {
            throw new WhisparrStoppedAnsweringException();
        }

        if (added.EverySceneFailed)
        {
            throw new InvalidOperationException(summary);
        }

        async Task<string> LinkAddedAsync()
        {
            var (refused, linkAddress) = await RecheckSetupAsync(scopes, ct).ConfigureAwait(false);
            if (refused is not null)
            {
                leftWorkUndone = true;
                return NothingLinked + " " + refused;
            }

            var linked = await ReflectOwnedJob.RunAsync(kind, coveId, scopes, LinkAimAt(linkAddress), progress, ct)
                .ConfigureAwait(false);
            await RecordRootReadingsAsync(scopes, linked.AddressRefusals).ConfigureAwait(false);
            stoppedAnswering = linked.Outcome == ReflectOwnedRunOutcome.StoppedAnswering;
            leftWorkUndone |= linked.LeftFilesUnlinked;

            return ReflectOwnedJob.SummaryOf(linked);
        }

        async Task<AddAllMissingAiming> AddAimAsync(IServiceProvider services, CancellationToken runCt)
        {
            if (await services.GetRequiredService<WhisparrTargets>()
                .ResolveForRunAsync(checkedAddress, runCt).ConfigureAwait(false) is not { } target)
            {
                throw NothingAdded(MonitorRefusalKind.NotConfigured, progress);
            }

            var resolved = await ResolveAddAllMissingAsync(
                kind,
                coveId,
                target,
                services.GetRequiredService<EntityIdentityPort>(),
                addCt => services.GetRequiredService<AddDefaultsResolver>()
                    .ForEntityInRunAsync(target, new MonitoredEntity(kind, coveId), addCt),
                runCt).ConfigureAwait(false);

            // The request that queued the run resolved the same values, so a refusal here is
            // something that changed since or a read that did not arrive. Failed rather than read as
            // a library with no scene to add.
            return resolved.Value ?? throw NothingAdded(resolved.Refusal, progress);
        }
    }

    private static InvalidOperationException NothingAdded(Refusal refusal, CoreJobProgress progress)
        => NothingDone("Nothing was added. " + RunRefusal.SentenceFor(refusal), progress);

    // How a run that did nothing ends. The pages read the summary of a failed run and the host shows
    // the failure, so both carry the reason.
    private static InvalidOperationException NothingDone(string reason, CoreJobProgress progress)
    {
        progress.SetSummary(reason);
        return new InvalidOperationException(reason);
    }
}
