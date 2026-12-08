using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;
// The SDK declares a job-progress interface of its own, and the one the host's job service hands a
// work delegate is the core's. An unqualified reference compiles and means the other one.
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapMonitoringBulkEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(BulkMonitorRoute,
            (MonitorBulkRequest request, ICurrentPrincipalAccessor principal, BackgroundWork work)
                => BulkMonitorEnqueue(request, principal, work))
            .WithName("WhisparrSyncBulkMonitor")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);

        endpoints.MapGet(JobStatusRoute,
            (string jobId, ICurrentPrincipalAccessor principal, IJobService jobs)
                => BulkJobStatusOf(jobId, principal, jobs))
            .WithName("WhisparrSyncGetJobStatus")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);
    }

    // Each id fans out into a per-entity request against a third party, so an uncapped array is an
    // unbounded fan-out.
    private const int MaxEntityIdsPerRequest = 1000;

    // The search verb becomes one search per scene against every indexer the instance has, so it
    // takes a lower bound than the other verbs.
    private const int MaxSceneSearchIdsPerRequest = 100;

    private string OwnJobTypePrefix => "ext:" + Id + ":";

    // The bound is applied before anything is encoded, so nothing is partially applied, and the
    // refusal carries the bound so the browser can name the limit. An empty selection is refused
    // rather than enqueued, because a run that does nothing still reads as work in the host's job
    // list.
    private static BadRequestProblem? SelectionRefusal(
        int count, int bound, string tooManyCode, string named)
    {
        if (count > bound)
        {
            return new BadRequestProblem(
                tooManyCode, $"The request named more than {bound} {named}.", bound);
        }

        return count == 0
            ? new BadRequestProblem("NOTHING_SELECTED", "The request named an empty selection.")
            : null;
    }

    internal Results<Accepted<JobEnqueued>, BadRequestProblem, ForbiddenProblem> BulkMonitorEnqueue(
        MonitorBulkRequest request,
        ICurrentPrincipalAccessor principal,
        BackgroundWork work)
    {
        var (jobs, scopes) = work;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        if (!TryParseSelectionType(request.EntityType, out _))
        {
            return new BadRequestProblem(
                "UNSUPPORTED_ENTITY_TYPE", "This extension does not monitor that kind of entity.");
        }

        // Checked before the id guards: a caller told to split an over-cap selection would resend
        // two halves that still name no verb.
        if (request.Verb is not { } verb)
        {
            return new BadRequestProblem("MISSING_VERB", "The request named no action to take.");
        }

        if (request.EntityIds is not { } entityIds)
        {
            return new BadRequestProblem("MISSING_ENTITY_IDS", "The request named no entities.");
        }

        if (SelectionRefusal(entityIds.Length, MaxEntityIdsPerRequest, "TOO_MANY_IDS", "entities")
            is { } refused)
        {
            return refused;
        }

        var parameters = MonitoringBulkJob.Encode(
            request.EntityType!, verb, request.Scope, entityIds);

        var caller = EntityAuthorization.Snapshot(principal.Current);

        // Exclusive so two batches over overlapping selections do not issue overlapping adds.
        var jobId = jobs.Enqueue(
            OwnJobTypePrefix + MonitoringBulkJob.JobId,
            $"[{Name}] Monitoring, {entityIds.Length} selected",
            (progress, ct) => RunBulkMonitorAsync(parameters, caller, scopes, progress, ct),
            exclusive: true);

        return TypedResults.Accepted((string?)null, new JobEnqueued(jobId));
    }

    // This route exists because Cove gates its own job route on unrestricted read, so a scoped
    // account is refused there even for a run it started itself.
    internal Results<Ok<BulkJobStatus>, NotFound, ForbiddenProblem> BulkJobStatusOf(
        string jobId, ICurrentPrincipalAccessor principal, IJobService jobs)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        // A job outside this extension's prefix is answered not found, not forbidden: forbidden
        // would confirm the id names a real job, which is what the host's gate withholds.
        var job = jobs.GetJob(jobId);
        return job is null || !job.Type.StartsWith(OwnJobTypePrefix, StringComparison.Ordinal)
            ? TypedResults.NotFound()
            : TypedResults.Ok(BulkJobStatus.From(job));
    }

    // Parameters are decoded tolerantly, so an unreadable batch does nothing rather than faulting
    // inside the host's job runner.
    private async Task RunBulkMonitorAsync(
        IReadOnlyDictionary<string, string> parameters,
        CovePrincipal? caller,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var batch = MonitoringBulkJob.Decode(parameters);
        var acting = TryParseSelectionType(batch.EntityType, out var kind) && batch.Verb is { } verb
            ? new BulkVerbs(this, batch, kind, verb, caller)
            : null;

        var run = acting is null
            ? MonitorBulkRun.NothingSelected
            : await acting.RunAsync(scopes, progress, ct).ConfigureAwait(false);

        // The instance the run reached, which is null when nothing resolved. With no instance there
        // are no readings to file.
        if (acting?.Target.Resolved is not null)
        {
            await RecordRootReadingsAsync(
                scopes, acting.Linking.AddressRefusals, acting.Linking.AddressedRoots)
                .ConfigureAwait(false);
        }

        // The host's progress carries no summary field, so the run's one line rides the final
        // report's sub-task. Cancellation is rethrown after that write, so the host classifies the
        // run as cancelled and the reader still sees what it managed to do.
        progress.Report(1d, MonitoringBulkJob.SummaryOf(run, acting?.Linking.Summary));
        ct.ThrowIfCancellationRequested();
    }

    // One selection under one verb. Held as a type rather than as closures over the run, so the
    // target read once for the batch and the linking accumulated across it have an owner.
    private sealed class BulkVerbs(
        WhisparrSync owner,
        MonitorBulkBatch batch,
        WhisparrEntityKind kind,
        MonitorBulkVerb verb,
        CovePrincipal? caller)
    {
        internal BatchTarget Target { get; } = new();

        internal BulkLinking Linking { get; } = new(kind, owner);

        // The search command on the instance takes an id array, so the whole selection is one call.
        // Every other verb is one call per entity.
        internal Task<MonitorBulkRun> RunAsync(
            IServiceScopeFactory scopes, CoreJobProgress progress, CancellationToken ct)
            => verb == MonitorBulkVerb.SearchAllMonitored
                ? MonitoringBulkJob.RunOneCallAsync(
                    batch.EntityIds, scopes, ReachAsync, AimOneAsync, SearchNamedAsync, progress, ct)
                : MonitoringBulkJob.RunAsync(
                    batch.EntityIds, scopes, ReachAsync, ActOnOneAsync, progress, ct);

        private Task<IReadOnlyList<int>> ReachAsync(
            IServiceProvider services, IReadOnlyList<int> coveIds, CancellationToken ct)
            => EntityAuthorization.AllowedOnlyAsync(
                services.GetRequiredService<IAuthorizationService>(),
                caller,
                CoveKindOf(kind),
                ReadPermissionOf(kind),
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
                kind,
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
                () => resolved.Instance.SearchMonitoredAsync(kind, entityIds, runCt),
                resolved,
                owner._log,
                runCt).ConfigureAwait(false);

            return searched is null
                ? MonitorRefusalKind.InstanceRefused
                : MonitoringProjector.Accepted(searched);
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
            if (verb == MonitorBulkVerb.Monitor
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

            return verb switch
            {
                MonitorBulkVerb.Monitor => await MonitorResolvedAsync(
                    new MonitoredEntity(kind, coveId),
                    resolved,
                    identities,
                    owner._log,
                    batch.Scope ?? resolved.DefaultMonitorScope,
                    EntityRootIn(services, resolved, FilesOfEntity(kind, coveId)),
                    entityCt).ConfigureAwait(false),
                MonitorBulkVerb.Unmonitor => await UnmonitorResolvedAsync(
                    kind, coveId, resolved, identities, owner._log, entityCt).ConfigureAwait(false),
                _ => throw new InvalidOperationException(
                    $"{verb} is not a verb the bulk surface carries."),
            };
        }
    }

    // Resolved once for the whole batch: it is one stored read and one credential read, and taking
    // them per entity would be one pair per entity.
    private sealed class BatchTarget
    {
        private bool _read;

        internal MonitoringTarget? Resolved { get; private set; }

        internal async Task<MonitoringTarget?> OfAsync(
            IServiceProvider services, CancellationToken ct)
        {
            if (_read)
            {
                return Resolved;
            }

            _read = true;
            Resolved = await ResolveTargetAsync(
                services.GetRequiredService<WhisparrAccess>(), ct).ConfigureAwait(false);
            return Resolved;
        }
    }

    // The linking half of a bulk run: aimed once for the batch, then accumulated per entity.
    //
    // The refusals are keyed by library root, not per entity: a per-entity list would grow with the
    // selection, and every entity under one root reaches the same reason.
    private sealed class BulkLinking(WhisparrEntityKind kind, WhisparrSync owner)
    {
        private readonly Dictionary<string, FolderAddressRefusal> _refusalByRoot =
            new(StringComparer.Ordinal);

        private readonly HashSet<string> _addressedRoots = new(StringComparer.Ordinal);

        private ReflectOwnedAiming? _through;
        private ReflectOwnedSkipReason? _skipped;
        private bool _aimed;
        private int _filesAttached;
        private int _foldersRefused;
        private int _entriesLeftUnderAnotherRoot;

        private int _filesWithoutAnEntry;

        private int _filesRefused;
        private bool _rootsCouldNotBeRead;

        internal IReadOnlyList<FolderAddressRefusal> AddressRefusals => [.. _refusalByRoot.Values];

        internal IReadOnlyList<string> AddressedRoots => [.. _addressedRoots];

        // Null where no instance was reached to aim at, which the summary states as an absence
        // rather than as a run that linked nothing.
        internal LinkedTally? Summary => _aimed
            ? new LinkedTally(
                _skipped,
                _filesAttached,
                _foldersRefused,
                AddressRefusals,
                _entriesLeftUnderAnotherRoot,
                _rootsCouldNotBeRead,
                _filesWithoutAnEntry,
                NotRecorded: _filesRefused)
            : null;

        internal async Task LinkAsync(
            IServiceProvider services,
            MonitoringTarget resolved,
            int coveId,
            CancellationToken ct)
        {
            await AimAsync(services, resolved, ct).ConfigureAwait(false);
            if (_through is not { } aimed)
            {
                return;
            }

            Add(await ReflectOwnedJob.RunOneAsync(services, aimed, kind, coveId, ct)
                .ConfigureAwait(false));
        }

        // The hard-link setting belongs to the instance, so it is read once for the batch rather
        // than once per entity.
        private async Task AimAsync(
            IServiceProvider services, MonitoringTarget resolved, CancellationToken ct)
        {
            if (_aimed)
            {
                return;
            }

            _aimed = true;
            var decision = await owner.ReflectOwnedDecisionAsync(resolved, ct)
                .ConfigureAwait(false);
            _skipped = decision.Reason;
            _through = decision.Act
                ? owner.AimedAt(resolved, services)
                : null;
        }

        private void Add(ReflectOwnedRun linked)
        {
            _filesAttached += linked.FilesAttached;
            _foldersRefused += linked.FoldersRefused;
            _entriesLeftUnderAnotherRoot += linked.EntriesLeftUnderAnotherRoot;
            _filesWithoutAnEntry += linked.FilesWithoutAnEntry;
            _filesRefused += linked.FilesRefused;
            _rootsCouldNotBeRead |= linked.RootsCouldNotBeRead;

            foreach (var root in linked.AddressedRoots ?? [])
            {
                _addressedRoots.Add(root);
            }

            foreach (var refusal in linked.AddressRefusals ?? [])
            {
                _refusalByRoot.TryAdd(refusal.CoveRoot, refusal);
            }
        }
    }

    // Read rather than write: what a scoped account is refused here is an entity Cove hides from it,
    // and read is the permission that decides whether it is hidden.
    private static string ReadPermissionOf(WhisparrEntityKind kind) => kind switch
    {
        WhisparrEntityKind.Studio => Permissions.StudiosRead,
        WhisparrEntityKind.Performer => Permissions.PerformersRead,
        WhisparrEntityKind.Tag => Permissions.TagsRead,
        _ => throw new ArgumentOutOfRangeException(
            nameof(kind), kind, "This is not an entity kind this product expresses."),
    };

    private static string CoveKindOf(WhisparrEntityKind kind) => kind switch
    {
        WhisparrEntityKind.Studio => EntityKinds.Studio,
        WhisparrEntityKind.Performer => EntityKinds.Performer,
        WhisparrEntityKind.Tag => EntityKinds.Tag,
        _ => throw new ArgumentOutOfRangeException(
            nameof(kind), kind, "This is not an entity kind this product expresses."),
    };

    // A route that reads its entity in the request is already narrowed by Cove's per-caller row
    // filter. One that hands the entity to a read as System is not, so it asks here first.
    private static async Task<bool> CallerMayReadAsync(
        IAuthorizationService authz,
        ICurrentPrincipalAccessor principal,
        WhisparrEntityKind kind,
        int coveId,
        CancellationToken ct)
        => (await EntityAuthorization.AllowedOnlyAsync(
                authz, principal.Current, CoveKindOf(kind), ReadPermissionOf(kind), [coveId], ct)
            .ConfigureAwait(false)).Count == 1;

    // Matched against the same constants the registration declares, so the spelling the selection
    // bar sends and the one the route accepts cannot drift apart.
    private static bool TryParseSelectionType(string? entityType, out WhisparrEntityKind kind)
    {
        switch (entityType)
        {
            case StudiosSelectionType:
                kind = WhisparrEntityKind.Studio;
                return true;
            case PerformersSelectionType:
                kind = WhisparrEntityKind.Performer;
                return true;
            default:
                kind = default;
                return false;
        }
    }
}
