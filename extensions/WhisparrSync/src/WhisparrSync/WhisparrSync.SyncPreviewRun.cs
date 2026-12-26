using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // What the count compares against is resolved at run start: the connected instance is a setting
    // a person can change while a run is queued. The summary is the last progress call, the host
    // writing its own unit line over JobInfo.Summary for a run declaring units.
    private static async Task RunSyncPreviewAsync(
        IExtensionServiceScopeFactory scopes, CoreJobProgress progress, CancellationToken ct)
    {
        var counted = await SyncPreviewJob.RunAsync(scopes, AimSyncPreviewAsync, ct)
            .ConfigureAwait(false);
        if (counted is null)
        {
            return;
        }

        progress.SetSummary(SyncPreviewJob.SummaryOf(counted));
        ct.ThrowIfCancellationRequested();
    }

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
