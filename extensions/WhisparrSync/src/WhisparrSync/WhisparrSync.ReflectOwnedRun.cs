using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Everything the run acts through is resolved when the run starts, because the hard-link
    // setting is the instance's to change between the route's read and the run.
    private async Task RunReflectOwnedAsync(
        WhisparrEntityKind kind,
        int coveId,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var run = await ReflectOwnedJob.RunAsync(kind, coveId, scopes, AimAsync, ct)
            .ConfigureAwait(false);

        await RecordRootReadingsAsync(scopes, run.AddressRefusals, run.AddressedRoots)
            .ConfigureAwait(false);

        // The host's progress carries no summary field, so the run's one line rides the final
        // report's sub-task. Cancellation is rethrown after that write, so the host classifies the
        // run as cancelled and the reader still sees what it managed to link.
        progress.Report(1d, ReflectOwnedJob.SummaryOf(run));
        ct.ThrowIfCancellationRequested();

        // A target that could not be resolved names no skip reason: pointing the reader at the
        // instance's hard-link setting would name a value nobody read.
        async Task<ReflectOwnedAim> AimAsync(IServiceProvider services, CancellationToken runCt)
        {
            if (await ResolveTargetAsync(
                    services.GetRequiredService<WhisparrAccess>(),
                    runCt).ConfigureAwait(false) is not { } target)
            {
                return new ReflectOwnedAim(null, null);
            }

            var decision = await ReflectOwnedDecisionAsync(target, runCt).ConfigureAwait(false);

            return decision.Act
                ? new ReflectOwnedAim(AimedAt(target, services), null)
                : new ReflectOwnedAim(null, decision.Reason);
        }
    }
}
