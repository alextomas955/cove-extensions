using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Linking;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Monitoring;

// The scenes are added unmonitored, so the run links their files in the same job: an owned
// scene Whisparr holds with no file reads as missing. The scenes have no unit of their own, so one
// failed unit stands for all the work left undone.
internal sealed class AddMyScenesJob(
    SetupRecheck setup,
    WhisparrTargets targets,
    LibrarySceneIdentityPort library,
    HeldEntityReader entities,
    AddDefaultsResolver adds,
    LinkAiming aiming,
    IServiceProvider services)
{
    internal async Task RunAsync(
        WhisparrEntityKind kind, int coveId, CoreJobProgress progress, CancellationToken ct)
    {
        var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
        if (refused is not null)
        {
            throw RunReport.NothingDone(SetupGate.NothingChangedSentence + " " + refused, progress);
        }

        var aimed = await AimAsync().ConfigureAwait(false);
        var added = await AddAllMissingPlanner.RunAsync(
                library.SceneIdentities(aimed.Source, new MonitoredEntity(kind, coveId), ct),
                aimed.Register,
                aimed.RefreshCatalogue,
                ct)
            .ConfigureAwait(false);
        var report = new RunReport(AddAllMissingJob.SummaryOf(added), added.Ending)
        {
            Unfinished = added.Failed > 0,
            NothingWorked = added.EverySceneFailed,
        };

        if (added.Ending is RunEnding.Reached && !added.NothingToRegister)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                report = await LinkAddedAsync(report).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                progress.SetSummary(AddAllMissingJob.SummaryOf(
                    added with { Ending = RunEnding.Cancelled }));
                throw;
            }
            catch (Exception failure)
                when (failure is InvalidOperationException or ConnectionChangedException)
            {
                progress.SetSummary(report.Summary + " " + failure.Message);
                throw;
            }
        }

        report.End(progress, ct);

        async Task<RunReport> LinkAddedAsync(RunReport adding)
        {
            var (notReady, linkAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
            if (notReady is not null)
            {
                return adding with
                {
                    Summary = adding.Summary + " " + LinkAiming.NothingLinked + " " + notReady,
                    Unfinished = true,
                };
            }

            var linked = await ReflectOwnedJob.RunAsync(
                    services,
                    await aiming.AtAsync(linkAddress, LinkAiming.NothingLinked, ct).ConfigureAwait(false),
                    kind,
                    coveId,
                    progress,
                    ct)
                .ConfigureAwait(false);
            await OutboundRefusalProjector.RecordAsync(
                    services.GetRequiredService<IExtensionServiceScopeFactory>(), linked.AddressRefusals)
                .ConfigureAwait(false);

            return adding with
            {
                Summary = adding.Summary + " " + ReflectOwnedJob.SummaryOf(linked),
                Ending = linked.Ending,
                Unfinished = adding.Unfinished || linked.LeftFilesUnlinked,
            };
        }

        async Task<AddAllMissingAiming> AimAsync()
        {
            if (await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is not { } target)
            {
                throw RunReport.NothingAdded(MonitorRefusalKind.NotConfigured, progress);
            }

            var resolved = await AddAllMissingAiming.ResolveAsync(
                kind,
                coveId,
                target,
                entities,
                addCt => adds.ForEntityInRunAsync(target, new MonitoredEntity(kind, coveId), addCt),
                ct).ConfigureAwait(false);

            // The request that queued the run resolved the same values, so a refusal here is
            // something that changed since or a read that did not arrive. Failed rather than read as
            // a library with no scene to add.
            return resolved.Value ?? throw RunReport.NothingAdded(resolved.Refusal, progress);
        }
    }
}
