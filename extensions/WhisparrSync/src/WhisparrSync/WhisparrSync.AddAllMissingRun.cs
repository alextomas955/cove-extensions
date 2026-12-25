using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // The scenes are added unmonitored, so the run links their files in the same job: an owned
    // scene Whisparr holds with no file reads as missing. Cancellation is rethrown after the summary
    // is written, so the host classifies the run as cancelled while the reader is still told what
    // it managed to add and link.
    private async Task RunAddAllMissingAsync(
        WhisparrEntityKind kind,
        int coveId,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var (notReady, checkedAddress) = await RecheckSetupAsync(scopes, ct).ConfigureAwait(false);
        if (notReady is not null)
        {
            progress.SetSummary(SetupGate.NothingChangedSentence + " " + notReady);
            return;
        }

        var added = await AddAllMissingJob.RunAsync(kind, coveId, scopes, AddAimAsync, ct)
            .ConfigureAwait(false);
        var summary = AddAllMissingJob.SummaryOf(added);

        var stoppedAnswering = added.Outcome == AddAllMissingRunOutcome.StoppedAnswering;
        if (!ct.IsCancellationRequested
            && !stoppedAnswering
            && added.Outcome != AddAllMissingRunOutcome.NothingToRegister)
        {
            summary += " " + await LinkAddedAsync().ConfigureAwait(false);
        }

        progress.SetSummary(summary);
        ct.ThrowIfCancellationRequested();

        if (stoppedAnswering)
        {
            throw new WhisparrStoppedAnsweringException();
        }

        async Task<string> LinkAddedAsync()
        {
            var (refused, linkAddress) = await RecheckSetupAsync(scopes, ct).ConfigureAwait(false);
            if (refused is not null)
            {
                return "No files were linked. " + refused;
            }

            var linked = await ReflectOwnedJob.RunAsync(kind, coveId, scopes, LinkAimAt(linkAddress), progress, ct)
                .ConfigureAwait(false);
            await RecordRootReadingsAsync(scopes, linked.AddressRefusals).ConfigureAwait(false);
            stoppedAnswering = linked.Outcome == ReflectOwnedRunOutcome.StoppedAnswering;

            return ReflectOwnedJob.SummaryOf(linked);
        }

        async Task<AddAllMissingAiming> AddAimAsync(IServiceProvider services, CancellationToken runCt)
        {
            if (await ResolveTargetAsync(
                    WhisparrAccess.ForRun(services, checkedAddress),
                    runCt).ConfigureAwait(false) is not { } target)
            {
                throw NothingAdded(MonitorRefusalKind.NotConfigured, progress);
            }

            var resolved = await ResolveAddAllMissingAsync(
                kind,
                coveId,
                target,
                services.GetRequiredService<IEntityIdentityPort>(),
                EntityRootIn(services, target, FilesOfEntity(kind, coveId)),
                runCt).ConfigureAwait(false);

            // The request that queued the run resolved the same values, so a refusal here is
            // something that changed since or a read that did not arrive. Failed rather than read as
            // a library with no scene to add.
            return resolved.Aiming ?? throw NothingAdded(resolved.Refusal, progress);
        }
    }

    // The pages read the summary of a failed run and the host shows the failure, so both carry the
    // reason.
    private static InvalidOperationException NothingAdded(
        MonitorRefusalKind refusal, CoreJobProgress progress)
    {
        var summary = "Nothing was added. " + RunRefusal.SentenceFor(refusal);
        progress.SetSummary(summary);
        return new InvalidOperationException(summary);
    }
}
