using Cove.Plugins;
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
    // How often the instance's command list is read again while it reads an entity's catalogue.
    private static readonly TimeSpan CatalogueReadPoll = TimeSpan.FromSeconds(5);

    // Everything the run acts through is resolved when the run starts, because the hard-link
    // setting is the instance's to change between the route's read and the run.
    private async Task RunReflectOwnedAsync(
        WhisparrEntityKind kind,
        int coveId,
        bool markListed,
        IExtensionServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var (refused, checkedAddress) = await RecheckSetupAsync(scopes, ct).ConfigureAwait(false);
        if (refused is not null)
        {
            // A monitor can have started the run, so the line names only what the run left undone.
            throw NothingDone(NothingLinkedSentence(markListed) + " " + refused, progress);
        }

        var run = await ReflectOwnedJob.RunAsync(
                kind,
                coveId,
                scopes,
                LinkAimAt(checkedAddress, NothingLinkedSentence(markListed)),
                progress,
                ct)
            .ConfigureAwait(false);

        await RecordRootReadingsAsync(scopes, run.AddressRefusals).ConfigureAwait(false);

        WhisparrSyncLog.ReflectOwnedEnded(
            _log,
            kind,
            run.LinksMade + run.LinksAlreadyThere,
            run.FilesAttached,
            run.FilesRefused,
            run.ScenesWithoutAnEntry);

        // Cancellation is rethrown after the summary, so the host classifies the run as cancelled
        // and the reader still sees what it managed to link.
        var summary = ReflectOwnedJob.SummaryOf(run);
        var stoppedAnswering = run.Outcome == ReflectOwnedRunOutcome.StoppedAnswering;
        var leftWorkUndone = run.LeftFilesUnlinked;
        if (markListed && run.Outcome == ReflectOwnedRunOutcome.Completed)
        {
            var marked = await MarkListedScenesAsync(
                    new MissingMonitorAllBatch(kind, coveId, TitleSearch: null, Filters: null),
                    checkedAddress,
                    scopes,
                    progress: null,
                    ct)
                .ConfigureAwait(false);
            if (marked.Outcome != MissingBulkRunOutcome.NothingToMark)
            {
                summary += " " + MissingBulkJob.SummaryAfterItsEntities(marked);
            }

            stoppedAnswering |= marked.Outcome == MissingBulkRunOutcome.StoppedAnswering;
            leftWorkUndone |= marked is
            { Outcome: MissingBulkRunOutcome.ScenesNotRead or MissingBulkRunOutcome.NotStarted }
                or { Failed: > 0 };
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
    }

    private const string NothingLinked = "No files were linked.";

    private static string NothingLinkedSentence(bool markListed)
        => markListed
            ? "No files were linked and the older scenes were not monitored."
            : NothingLinked;

    // One scene a reader asked to link. A setup check that failed is this run's whole result, so it
    // fails with that reason rather than ending as a link that worked.
    private async Task RunSceneLinkAsync(
        SceneToLink scene, IExtensionServiceScopeFactory scopes, CoreJobProgress progress, CancellationToken ct)
    {
        if (await RunSceneLinksAsync([scene], scopes, (_, _) => { }, progress, ct).ConfigureAwait(false)
            is { } notReady)
        {
            throw new InvalidOperationException(notReady);
        }
    }

    // Each scene through the same hand-over an entity's run gives its own, so the scene gets the same
    // folder, the same names and the same entry. Answers why where a setup check failed and nothing was
    // sent, and null otherwise.
    private async Task<string?> RunSceneLinksAsync(
        IReadOnlyList<SceneToLink> scenes,
        IExtensionServiceScopeFactory scopes,
        Action<SceneToLink, bool> answered,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var (refused, checkedAddress) = await RecheckSetupAsync(scopes, ct).ConfigureAwait(false);
        if (refused is not null)
        {
            var notReady = SetupGate.NothingChangedSentence + " " + refused;
            ReflectOwnedJob.ReportUnfinished(progress);
            progress.SetSummary(notReady);
            return notReady;
        }

        var run = await ReflectOwnedJob.RunScenesAsync(
                scenes, scopes, LinkAimAt(checkedAddress), answered, ct)
            .ConfigureAwait(false);

        await RecordRootReadingsAsync(scopes, run.AddressRefusals).ConfigureAwait(false);

        // The reader named these scenes, so one Whisparr has no entry for is work left undone. An
        // entity's run passes over such scenes, because its scope can leave them out on purpose.
        if (run.LeftFilesUnlinked || run.ScenesWithoutAnEntry > 0)
        {
            ReflectOwnedJob.ReportUnfinished(progress);
        }

        progress.SetSummary(ReflectOwnedJob.SummaryOf(run));
        ct.ThrowIfCancellationRequested();

        if (run.Outcome == ReflectOwnedRunOutcome.StoppedAnswering)
        {
            throw new WhisparrStoppedAnsweringException();
        }

        return null;
    }

    private async Task RunAddedFilesLinkAsync(
        IExtensionServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var afterScan = Interlocked.Exchange(ref _addedFilesLinkAfterScan, false);
        var (refused, checkedAddress) = await RecheckSetupAsync(scopes, ct).ConfigureAwait(false);
        if (refused is not null)
        {
            ReflectOwnedJob.ReportUnfinished(progress);
            progress.SetSummary(SetupGate.NothingChangedSentence + " " + refused);
            return;
        }

        ReflectOwnedRun run;
        AddedFilesLeft? left;
        try
        {
            (run, left) = await ReflectOwnedJob.RunAddedFilesAsync(
                    scopes,
                    LinkAimAt(checkedAddress),
                    AddedFilesPageSize,
                    afterScan,
                    row => _addedFilesLinkReadsThrough = row,
                    ct)
                .ConfigureAwait(false);
        }
        finally
        {
            _addedFilesLinkReadsThrough = 0;
        }

        await RecordRootReadingsAsync(scopes, run.AddressRefusals).ConfigureAwait(false);

        if (run.LeftFilesUnlinked || left is AddedFilesLeft.UnreadAnswer)
        {
            ReflectOwnedJob.ReportUnfinished(progress);
        }

        progress.SetSummary(ReflectOwnedJob.SummaryOf(run, left));
        ct.ThrowIfCancellationRequested();
    }

    private Func<IServiceProvider, CancellationToken, Task<EntityLinkAiming?>> LinkAimAt(
        string? checkedAddress, string nothingLinked = NothingLinked)
        => async (services, ct) => await ResolveTargetAsync(
                WhisparrAccess.ForRun(services, checkedAddress),
                ct).ConfigureAwait(false) is { } target
            ? LinkAimingFor(target, services, nothingLinked)
            : null;

    // The one statement of an entity's run, reached by the entity's own run and by a selection's
    // per-entity step alike, so a selection cannot behave differently from a click.
    private EntityLinkAiming LinkAimingFor(
        MonitoringTarget target, IServiceProvider services, string nothingLinked)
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
        MonitoringTarget target,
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
        if (reading.Held is not { } held)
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
