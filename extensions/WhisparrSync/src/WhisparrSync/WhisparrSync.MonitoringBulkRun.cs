using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
// The SDK declares a job-progress interface of its own, and the one the host's job service hands a
// work delegate is the core's. An unqualified reference compiles and means the other one.
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private async Task RunBulkMonitorAsync(
        MonitorBulkBatch batch,
        CovePrincipal? caller,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var acting = new BulkVerbs(this, batch, caller, progress);
        var run = await acting.RunAsync(scopes, progress, ct).ConfigureAwait(false);

        // The instance the run reached, which is null when nothing resolved. With no instance there
        // are no readings to file.
        if (acting.Target.Resolved is not null)
        {
            await RecordRootReadingsAsync(
                scopes, acting.Linking.AddressRefusals, acting.Linking.AddressedRoots)
                .ConfigureAwait(false);
        }

        // The host's progress carries no summary field, so the run's one line rides the final
        // report's sub-task. Cancellation is rethrown after that write, so the host classifies the
        // run as cancelled and the reader still sees what it managed to do.
        progress.Report(1d, MonitoringBulkJob.SummaryOf(run, acting.Linking.Summary));
        ct.ThrowIfCancellationRequested();
    }

    // One selection under one verb. Held as a type rather than as closures over the run, so the
    // target read once for the batch and the linking accumulated across it have an owner.
    private sealed class BulkVerbs(
        WhisparrSync owner,
        MonitorBulkBatch batch,
        CovePrincipal? caller,
        CoreJobProgress progress)
    {
        internal BatchTarget Target { get; } = new();

        internal BulkLinking Linking { get; } = new(batch.Kind, owner, progress);

        // The search command on the instance takes an id array, so the whole selection is one call.
        // Every other verb is one call per entity.
        internal Task<MonitorBulkRun> RunAsync(
            IServiceScopeFactory scopes, CoreJobProgress progress, CancellationToken ct)
            => batch.Verb == MonitorBulkVerb.SearchAllMonitored
                ? MonitoringBulkJob.RunOneCallAsync(
                    batch.EntityIds, scopes, ReachAsync, AimOneAsync, SearchNamedAsync, progress, ct)
                : MonitoringBulkJob.RunAsync(
                    batch.EntityIds, scopes, ReachAsync, ActOnOneAsync, progress, ct);

        private Task<IReadOnlyList<int>> ReachAsync(
            IServiceProvider services, IReadOnlyList<int> coveIds, CancellationToken ct)
            => EntityAuthorization.AllowedOnlyAsync(
                services.GetRequiredService<IAuthorizationService>(),
                caller,
                CoveKindOf(batch.Kind),
                ReadPermissionOf(batch.Kind),
                coveIds,
                ct);

        private async Task<MonitoringBulkJob.MonitorBulkAim> AimOneAsync(
            IServiceProvider services, int coveId, CancellationToken entityCt)
        {
            if (await Target.OfAsync(services, entityCt).ConfigureAwait(false) is not { } resolved)
            {
                return new MonitoringBulkJob.MonitorBulkAim(null, MonitorRefusalKind.NotConfigured);
            }

            var reading = await ReadHeldEntityAsync(
                batch.Kind,
                coveId,
                resolved,
                services.GetRequiredService<IEntityIdentityPort>(),
                owner._log,
                entityCt).ConfigureAwait(false);
            return new MonitoringBulkJob.MonitorBulkAim(reading.Held?.EntityId, reading.Refusal);
        }

        // The instance answers the command, not the ids inside it, so its one answer is every named
        // entity's outcome.
        private async Task<MonitorRefusalKind> SearchNamedAsync(
            IServiceProvider services, IReadOnlyList<int> entityIds, CancellationToken runCt)
        {
            if (await Target.OfAsync(services, runCt).ConfigureAwait(false) is not { } resolved)
            {
                return MonitorRefusalKind.NotConfigured;
            }

            var searched = await ContainedAsync(
                () => resolved.Instance.SearchMonitoredAsync(batch.Kind, entityIds, runCt),
                resolved,
                owner._log,
                runCt).ConfigureAwait(false);

            return searched is null
                ? MonitorRefusalKind.InstanceRefused
                : searched.Outcome();
        }

        private async Task<MonitorRefusalKind> ActOnOneAsync(
            IServiceProvider services, int coveId, CancellationToken entityCt)
        {
            if (await Target.OfAsync(services, entityCt).ConfigureAwait(false) is not { } resolved)
            {
                return MonitorRefusalKind.NotConfigured;
            }

            var view = await ActOnResolvedAsync(services, coveId, resolved, entityCt)
                .ConfigureAwait(false);

            // Inline rather than enqueued: this is already inside a run, and enqueuing per entity
            // would turn one gesture into a run per entity.
            if (batch.Verb == MonitorBulkVerb.Monitor
                && view is { Refusal: MonitorRefusalKind.None, Monitored: true })
            {
                await Linking.LinkAsync(services, resolved, coveId, entityCt).ConfigureAwait(false);
            }

            return view.Refusal;
        }

        // The same path the single-entity route takes, so a selection cannot behave differently from
        // a click. A refusal is answered per entity there rather than failing the batch.
        private async Task<EntityMonitoringView> ActOnResolvedAsync(
            IServiceProvider services,
            int coveId,
            MonitoringTarget resolved,
            CancellationToken entityCt)
        {
            var identities = services.GetRequiredService<IEntityIdentityPort>();

            return batch.Verb switch
            {
                MonitorBulkVerb.Monitor => await MonitorResolvedAsync(
                    new MonitoredEntity(batch.Kind, coveId),
                    resolved,
                    identities,
                    owner._log,
                    batch.Scope ?? resolved.DefaultMonitorScope,
                    EntityRootIn(services, resolved, FilesOfEntity(batch.Kind, coveId)),
                    entityCt).ConfigureAwait(false),
                MonitorBulkVerb.Unmonitor => await UnmonitorResolvedAsync(
                    batch.Kind, coveId, resolved, identities, owner._log, entityCt).ConfigureAwait(false),
                _ => throw new InvalidOperationException(
                    $"{batch.Verb} is not a verb the bulk surface carries."),
            };
        }
    }

    // The linking half of a bulk run: aimed once for the batch, then accumulated per entity.
    //
    // The refusals are keyed by library root, not per entity: a per-entity list would grow with the
    // selection, and every entity under one root reaches the same reason.
    //
    // Each entity waits for the instance's catalogue read of it, as a click does. The instance reads
    // the selection's catalogues at the same time, so the waits overlap rather than add up.
    private sealed class BulkLinking(WhisparrEntityKind kind, WhisparrSync owner, CoreJobProgress progress)
    {
        private readonly LinkTally _tally = new();

        private EntityLinkAiming? _aimed;

        internal IReadOnlyList<FolderAddressRefusal> AddressRefusals
            => _tally.Total.AddressRefusals ?? [];

        internal IReadOnlyList<string> AddressedRoots => _tally.Total.AddressedRoots ?? [];

        // Null where no instance was reached to aim at, which the summary states as an absence
        // rather than as a run that linked nothing.
        internal ReflectOwnedRun? Summary
            => _aimed is null ? null : _tally.Total with { Skipped = _aimed.Link.Skipped };

        internal async Task LinkAsync(
            IServiceProvider services,
            MonitoringTarget resolved,
            int coveId,
            CancellationToken ct)
        {
            // The hard-link setting belongs to the instance, so it is read once for the batch
            // rather than once per entity.
            _aimed ??= await owner.EntityLinkAimingAsync(resolved, services, ct)
                .ConfigureAwait(false);
            if (_aimed.Link.Through is null)
            {
                return;
            }

            _tally.Add(await ReflectOwnedJob.RunOneAsync(services, _aimed, kind, coveId, progress, ct)
                .ConfigureAwait(false));
        }
    }
}
