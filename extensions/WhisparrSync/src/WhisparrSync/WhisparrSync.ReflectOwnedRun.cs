using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Jobs;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // How often the instance's command list is read again while it reads an entity's catalogue.
    private static readonly TimeSpan CatalogueReadPoll = TimeSpan.FromSeconds(5);

    // Everything the run acts through is resolved when the run starts, because the hard-link
    // setting is the instance's to change between the route's read and the run.
    private sealed class LinkEntityFilesJob(
        WhisparrSync owner, IServiceProvider services, SetupRecheck setup)
    {
        internal async Task RunAsync(
            WhisparrEntityKind kind,
            int coveId,
            bool markListed,
            CoreJobProgress progress,
            CancellationToken ct)
        {
            var nothingLinked = NothingLinkedSentence(markListed);
            var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
            if (refused is not null)
            {
                // A monitor can have started the run, so the line names only what the run left undone.
                throw RunReport.NothingDone(nothingLinked + " " + refused, progress);
            }

            var run = await ReflectOwnedJob.RunAsync(
                    services,
                    await owner.LinkAimAtAsync(services, checkedAddress, nothingLinked, ct).ConfigureAwait(false),
                    kind,
                    coveId,
                    progress,
                    ct)
                .ConfigureAwait(false);

            await OutboundRefusalProjector.RecordAsync(
                    services.GetRequiredService<IExtensionServiceScopeFactory>(), run.AddressRefusals)
                .ConfigureAwait(false);

            WhisparrSyncLog.ReflectOwnedEnded(
                owner._log,
                kind,
                run.LinksMade + run.LinksAlreadyThere,
                run.FilesAttached,
                run.FilesRefused,
                run.ScenesWithoutAnEntry);

            var report = new RunReport(ReflectOwnedJob.SummaryOf(run), run.Ending)
            {
                Unfinished = run.LeftFilesUnlinked,
            };
            if (markListed && run.Ending is RunEnding.Reached)
            {
                var marked = await owner.MarkListedScenesAsync(
                        new MissingMonitorAllBatch(kind, coveId, TitleSearch: null, Filters: null),
                        checkedAddress,
                        services,
                        progress: null,
                        ct)
                    .ConfigureAwait(false);
                if (marked.Outcome != MissingBulkRunOutcome.NothingToMark)
                {
                    report = report with
                    {
                        Summary = report.Summary + " " + MissingBulkJob.SummaryAfterItsEntities(marked),
                        Ending = marked.Ending,
                        Unfinished = report.Unfinished
                            || marked is
                        { Outcome: MissingBulkRunOutcome.ScenesNotRead or MissingBulkRunOutcome.NotStarted }
                                or { Failed: > 0 },
                    };
                }
            }

            report.End(progress, ct);
        }
    }

    private const string NothingLinked = "No files were linked.";

    private static string NothingLinkedSentence(bool markListed)
        => markListed
            ? "No files were linked and the older scenes were not monitored."
            : NothingLinked;

    // One scene a reader asked to link. A setup check that failed is this job's whole result, so it
    // fails with that reason rather than ending as a link that worked.
    private sealed class LinkSceneFileJob(SceneLinking linking)
    {
        internal async Task RunAsync(SceneToLink scene, CoreJobProgress progress, CancellationToken ct)
        {
            if (await linking.RunAsync([scene], (_, _) => { }, progress, ct).ConfigureAwait(false)
                is { } notReady)
            {
                throw new InvalidOperationException(notReady);
            }
        }
    }

    // Each scene through the same hand-over an entity's run gives its own, so the scene gets the same
    // folder, the same names and the same entry.
    private sealed class SceneLinking(WhisparrSync owner, IServiceProvider services, SetupRecheck setup)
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
                    await owner.LinkAimAtAsync(services, checkedAddress, NothingLinked, ct).ConfigureAwait(false),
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

    private sealed class LinkAddedFilesJob(
        WhisparrSync owner, IServiceProvider services, SetupRecheck setup)
    {
        internal async Task RunAsync(CoreJobProgress progress, CancellationToken ct)
        {
            var afterScan = Interlocked.Exchange(ref owner._addedFilesLinkAfterScan, false);
            var (refused, checkedAddress) = await setup.ReadAsync(ct).ConfigureAwait(false);
            if (refused is not null)
            {
                // Nobody pressed this job, and the next one takes the same files, so it does not fail.
                RunReport.ReportUnfinished(progress);
                progress.SetSummary(SetupGate.NothingChangedSentence + " " + refused);
                return;
            }

            ReflectOwnedRun run;
            AddedFilesLeft? left;
            try
            {
                (run, left) = await ReflectOwnedJob.RunAddedFilesAsync(
                        services,
                        aimCt => owner.LinkAimAtAsync(services, checkedAddress, NothingLinked, aimCt),
                        owner.AddedFilesPageSize,
                        afterScan,
                        row => owner._addedFilesLinkReadsThrough = row,
                        ct)
                    .ConfigureAwait(false);
            }
            finally
            {
                owner._addedFilesLinkReadsThrough = 0;
            }

            await OutboundRefusalProjector.RecordAsync(
                    services.GetRequiredService<IExtensionServiceScopeFactory>(), run.AddressRefusals)
                .ConfigureAwait(false);

            new RunReport(ReflectOwnedJob.SummaryOf(run, left))
            {
                Unfinished = run.LeftFilesUnlinked || left is AddedFilesLeft.UnreadAnswer,
            }.End(progress, ct);
        }
    }

    private async Task<EntityLinkAiming?> LinkAimAtAsync(
        IServiceProvider services, string? checkedAddress, string nothingLinked, CancellationToken ct)
        => await services.GetRequiredService<WhisparrTargets>()
                .ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is { } target
            ? LinkAimingFor(target, services, nothingLinked)
            : null;

    // The one statement of an entity's run, reached by the entity's own run and by a selection's
    // per-entity step alike, so a selection cannot behave differently from a click.
    private EntityLinkAiming LinkAimingFor(
        WhisparrTarget target, IServiceProvider services, string nothingLinked)
    {
        if (target.Source is not { } source)
        {
            throw new InvalidOperationException(nothingLinked + " " + RunRefusal.SourceNotRead);
        }

        return new EntityLinkAiming(
            source,
            AimedAt(target, services),
            TreeFor(services, source),
            ReadingHeldScenesThrough(target),
            MovingHeldScenesThrough(target),
            ReadingFilesThrough(target),
            (entity, progress, waitCt) => WaitForCatalogueReadAsync(
                entity, target, services, progress, waitCt),
            (entity, listCt) => ListPerformersAsync(entity, target, services, listCt))
        {
            Unanswered = target.Unanswered,
        };
    }

    // The instance makes an entity's scene entries by reading its catalogue, which an add starts and
    // which takes a while on a large entity. A run started before
    // that read ends finds no entry for the scenes it has not reached yet. This only reads the
    // command list: it never starts a read, so an entity the instance already holds costs nothing
    // but the one list read. A list that cannot be read ends the wait rather than holding the run.
    private static async Task WaitForCatalogueReadAsync(
        MonitoredEntity entity,
        WhisparrTarget target,
        IServiceProvider services,
        CoreJobProgress? progress,
        CancellationToken ct)
    {
        var reading = await ReadHeldEntityAsync(
            entity.Kind,
            entity.CoveId,
            target,
            services.GetRequiredService<EntityIdentityPort>(),
            ct).ConfigureAwait(false);
        if (reading.Value is not { } held)
        {
            return;
        }

        var clock = services.GetRequiredService<TimeProvider>();
        while ((await target.Instance.IsCatalogueReadPendingAsync(entity.Kind, held.EntityId, ct)
                   .ConfigureAwait(false)).Value.GetValueOrDefault())
        {
            progress?.Report(0d, WaitingForCatalogueSentence(entity.Kind));
            await Task.Delay(CatalogueReadPoll, clock, ct).ConfigureAwait(false);
        }
    }

    private static string WaitingForCatalogueSentence(WhisparrEntityKind kind)
        => kind == WhisparrEntityKind.Performer
            ? "Waiting for Whisparr to finish reading this performer's scene list."
            : "Waiting for Whisparr to finish reading this studio's scene list.";
}
