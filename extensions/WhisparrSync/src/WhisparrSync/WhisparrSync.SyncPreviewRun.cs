using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // What the count compares against is resolved at run start: the connected instance is a setting
    // a person can change while a run is queued.
    private sealed class CountWhatWouldSyncJob(IServiceProvider services)
    {
        internal async Task RunAsync(CoreJobProgress progress, CancellationToken ct)
        {
            if (await CountWhatWouldSyncAsync(services, ct).ConfigureAwait(false) is { } counted)
            {
                new RunReport(SyncPreviewJob.SummaryOf(counted)).End(progress, ct);
            }
        }
    }

    // Null where no instance is connected any more.
    private static async Task<SyncPreviewView?> CountWhatWouldSyncAsync(
        IServiceProvider services, CancellationToken ct)
        => await AimSyncPreviewAsync(services, ct).ConfigureAwait(false) is { } aimed
            ? await SyncPreviewJob.RunAsync(services, aimed, ct).ConfigureAwait(false)
            : null;

    private static async Task<SyncPreviewAiming?> AimSyncPreviewAsync(
        IServiceProvider services, CancellationToken ct)
    {
        var target = await services.GetRequiredService<WhisparrTargets>()
            .ResolveConnectedAsync(ct)
            .ConfigureAwait(false);

        if (target is null)
        {
            return null;
        }

        if (target.Source is not { } source)
        {
            throw new InvalidOperationException(SourceNotRead);
        }

        return new SyncPreviewAiming(
            target.Binding.Instance,
            source,
            IdentityEndpoint.StandardFor(source),
            target.Instance.ReadHeldSceneCardsAsync);
    }
}
