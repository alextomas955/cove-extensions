using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Library;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // What the count compares against is resolved at run start: the connected instance is a setting
    // a person can change while a run is queued. The summary is the last progress call, the host
    // writing its own unit line over JobInfo.Summary for a run declaring units.
    private async Task RunSyncPreviewAsync(
        IServiceScopeFactory scopes, CoreJobProgress progress, CancellationToken ct)
    {
        var counted = await SyncPreviewJob.RunAsync(scopes, AimAsync, _log, ct).ConfigureAwait(false);
        if (counted is null)
        {
            return;
        }

        progress.SetSummary(SyncPreviewJob.SummaryOf(counted));
        ct.ThrowIfCancellationRequested();

        static async Task<SyncPreviewAiming?> AimAsync(IServiceProvider services, CancellationToken runCt)
        {
            var target = await ResolveTargetAsync(
                    services.GetRequiredService<WhisparrAccess>(),
                    runCt)
                .ConfigureAwait(false);

            if (target is null)
            {
                return null;
            }

            return target.Source is { } source
                ? new SyncPreviewAiming(
                    target.Binding.Instance, source, target.Instance.ReadHeldSceneCardsAsync)
                : throw new InvalidOperationException(SourceNotRead);
        }
    }
}
