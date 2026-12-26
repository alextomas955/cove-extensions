using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Linking;

// Each scene through the same hand-over an entity's run gives its own, so the scene gets the same
// folder, the same names and the same entry.
internal sealed class SceneLinking(
    SetupRecheck setup, LinkAiming aiming, IServiceProvider services)
{
    // Answers why where a setup check failed and nothing was sent, and null otherwise.
    internal async Task<string?> RunAsync(
        IReadOnlyList<SceneToLink> scenes,
        Action<SceneToLink, bool> answered,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            var notReady = SetupGate.NothingChangedSentence + " " + refused;
            RunReport.ReportUnfinished(progress);
            progress.SetSummary(notReady);
            return notReady;
        }

        var run = await ReflectOwnedJob.RunScenesAsync(
                scenes,
                services,
                await aiming.AtAsync(checkedAddress, LinkAiming.NothingLinked, ct).ConfigureAwait(false),
                answered,
                ct)
            .ConfigureAwait(false);

        await OutboundRefusalProjector.RecordAsync(
                services.GetRequiredService<IExtensionServiceScopeFactory>(), run.AddressRefusals)
            .ConfigureAwait(false);

        // The reader named these scenes, so one Whisparr has no entry for is work left undone. An
        // entity's run passes over such scenes, because its scope can leave them out on purpose.
        new RunReport(ReflectOwnedJob.SummaryOf(run), run.Ending)
        {
            Unfinished = run.LeftFilesUnlinked || run.ScenesWithoutAnEntry > 0,
        }.End(progress, ct);

        return null;
    }
}
