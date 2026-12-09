using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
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
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var run = await ReflectOwnedJob.RunAsync(kind, coveId, scopes, AimAsync, progress, ct)
            .ConfigureAwait(false);

        await RecordRootReadingsAsync(scopes, run.AddressRefusals, run.AddressedRoots)
            .ConfigureAwait(false);

        WhisparrSyncLog.ReflectOwnedEnded(
            _log,
            kind,
            run.LinksMade + run.LinksAlreadyThere,
            run.FilesAttached,
            run.FilesRefused,
            run.ScenesWithoutAnEntry);

        // The host's progress carries no summary field, so the run's one line rides the final
        // report's sub-task. Cancellation is rethrown after that write, so the host classifies the
        // run as cancelled and the reader still sees what it managed to link.
        progress.Report(1d, ReflectOwnedJob.SummaryOf(run));
        ct.ThrowIfCancellationRequested();

        // A target that could not be resolved names no skip reason: pointing the reader at the
        // instance's hard-link setting would name a value nobody read.
        async Task<EntityLinkAiming?> AimAsync(IServiceProvider services, CancellationToken runCt)
            => await ResolveTargetAsync(
                    services.GetRequiredService<WhisparrAccess>(),
                    runCt).ConfigureAwait(false) is { } target
                ? await EntityLinkAimingAsync(target, services, runCt).ConfigureAwait(false)
                : null;
    }

    // The one statement of an entity's run, reached by the entity's own run and by a selection's
    // per-entity step alike, so a selection cannot behave differently from a click.
    private async Task<EntityLinkAiming> EntityLinkAimingAsync(
        MonitoringTarget target, IServiceProvider services, CancellationToken ct)
    {
        if (target.Source is not { } source)
        {
            throw new InvalidOperationException(SourceNotRead);
        }

        return new EntityLinkAiming(
            source,
            await LinkOwnedAimAsync(target, services, ct).ConfigureAwait(false),
            TreeFor(services, source),
            ReadingHeldScenesThrough(target),
            MovingHeldScenesThrough(target),
            ReadingFilesThrough(target),
            (entity, progress, waitCt) => WaitForCatalogueReadAsync(
                entity, target, services, progress, waitCt));
    }

    // The instance makes an entity's scene entries by reading its catalogue, which it starts on its
    // own when an entity is added and which can run for hours on a large one. A run started before
    // that read ends finds no entry for the scenes it has not reached yet. This only reads the
    // command list: it never starts a read, so an entity the instance already holds costs nothing
    // but the one list read. A list that cannot be read ends the wait rather than holding the run.
    private async Task WaitForCatalogueReadAsync(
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
            services.GetRequiredService<IEntityIdentityPort>(),
            _log,
            ct).ConfigureAwait(false);
        if (reading.Held is not { } held)
        {
            return;
        }

        var clock = services.GetRequiredService<TimeProvider>();
        while (await target.Instance.IsCatalogueReadPendingAsync(entity.Kind, held.EntityId, ct)
                   .ConfigureAwait(false) is true)
        {
            progress?.Report(0d, WaitingForCatalogueSentence(entity.Kind));
            await Task.Delay(CatalogueReadPoll, clock, ct).ConfigureAwait(false);
        }
    }

    private static string WaitingForCatalogueSentence(WhisparrEntityKind kind)
        => kind == WhisparrEntityKind.Performer
            ? "Waiting for Whisparr to finish reading this performer's catalogue."
            : "Waiting for Whisparr to finish reading this studio's catalogue.";
}
