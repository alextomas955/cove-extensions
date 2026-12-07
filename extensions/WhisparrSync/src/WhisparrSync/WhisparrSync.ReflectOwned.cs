using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapReflectOwnedEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(ReflectOwnedRoute,
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrAccess whisparr, IEntityIdentityPort identities,
             BackgroundWork work, CancellationToken ct)
                => ReflectOwnedEntityAsync(
                    route, principal, whisparr, identities, work, ct))
            .WithName("WhisparrSyncReflectOwned")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);
    }

    // The route takes no body: the entity comes from the route, the folders from the library, and
    // the identity from stored rows, so a caller supplies nothing the outbound request carries.
    // The hard-link setting is read before anything leaves, and a skip is answered rather than
    // enqueued, because with that setting off every matched file would be copied in full.
    // Enqueued rather than awaited, so a caller does not hold a request thread for the length of
    // an entity's folder set.
    internal async Task<Results<Ok<ReflectOwnedEnqueued>, Accepted<ReflectOwnedEnqueued>, BadRequest, ForbiddenProblem>>
        ReflectOwnedEntityAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            IEntityIdentityPort identities,
            BackgroundWork work,
            CancellationToken ct)
    {
        var (jobs, _) = work;

        var (kind, coveId) = route;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(identities);
        ArgumentNullException.ThrowIfNull(jobs);

        if (!Enum.TryParse<WhisparrEntityKind>(kind, ignoreCase: true, out var entityKind)
            || !Enum.IsDefined(entityKind)
            || !MonitorsKind(entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { } target)
        {
            return TypedResults.Ok(Refusing(MonitorRefusalKind.NotConfigured));
        }

        var identity = await IdentityOfAsync(identities, entityKind, coveId, target, ct)
            .ConfigureAwait(false);
        if (identity.ForeignId is null)
        {
            return TypedResults.Ok(Refusing(identity.Refusal));
        }

        var decision = await ReflectOwnedDecisionAsync(target, ct).ConfigureAwait(false);
        if (!decision.Act)
        {
            return TypedResults.Ok(
                new ReflectOwnedEnqueued(decision.Reason, null, MonitorRefusalKind.None));
        }

        return TypedResults.Accepted(
            (string?)null,
            new ReflectOwnedEnqueued(
                null, EnqueueReflectOwned(work, entityKind, coveId), MonitorRefusalKind.None));

        static ReflectOwnedEnqueued Refusing(MonitorRefusalKind refusal)
            => new(null, null, refusal);
    }

    // Exclusive: two entities can hold files in one folder, since a video carries a studio and its
    // performers at once, so overlapping runs would issue overlapping attaches for one directory.
    private string EnqueueReflectOwned(
        BackgroundWork work, WhisparrEntityKind kind, int coveId)
    {
        var (jobs, scopes) = work;

        var parameters = ReflectOwnedJob.Encode(kind, coveId);

        return jobs.Enqueue(
            OwnJobTypePrefix + ReflectOwnedJob.JobId,
            $"[{Name}] Reflect owned, one {kind}",
            (progress, ct) => RunReflectOwnedAsync(parameters, scopes, progress, ct),
            exclusive: true);
    }

    // Everything the run acts through is resolved when the run starts, because the hard-link
    // setting is the instance's to change between the route's read and the run.
    private async Task RunReflectOwnedAsync(
        IReadOnlyDictionary<string, string> parameters,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var run = await ReflectOwnedJob.RunAsync(
            ReflectOwnedJob.Decode(parameters), scopes, AimAsync, ct).ConfigureAwait(false);

        await RecordRootReadingsAsync(scopes, run.AddressRefusals, run.AddressedRoots)
            .ConfigureAwait(false);

        // The host's progress carries no summary field, so the run's one line rides the final
        // report's sub-task. Cancellation is rethrown after that write, so the host classifies the
        // run as cancelled and the reader still sees what it managed to link.
        progress.Report(1d, ReflectOwnedJob.SummaryOf(run));
        ct.ThrowIfCancellationRequested();

        // A target that could not be resolved names no skip reason: pointing the reader at the
        // instance's hard-link setting would name a value nobody read.
        async Task<ReflectOwnedAim> AimAsync(IServiceProvider services, CancellationToken runCt)
        {
            if (await ResolveTargetAsync(
                    services.GetRequiredService<WhisparrAccess>(),
                    runCt).ConfigureAwait(false) is not { } target)
            {
                return new ReflectOwnedAim(null, null);
            }

            var decision = await ReflectOwnedDecisionAsync(target, runCt).ConfigureAwait(false);

            return decision.Act
                ? new ReflectOwnedAim(AimedAt(target, services), null)
                : new ReflectOwnedAim(null, decision.Reason);
        }
    }

    // The one statement of the work, reached by the entity's own run and by a selection's
    // per-entity step alike, so a selection cannot behave differently from a click.
    private ReflectOwnedAiming AimedAt(MonitoringTarget target, IServiceProvider services)
        => new(
            AddressingThrough(target, services.GetRequiredService<IFolderAddressPort>()),
            async (folder, readCt) => (await ContainedAsync(
                    () => target.Instance.ListImportableFilesAsync(
                        folder, readCt),
                    target,
                    _log,
                    readCt).ConfigureAwait(false))
                is { } parsed && MonitoringProjector.Accepted(parsed) == MonitorRefusalKind.None
                    ? ImportableListing.Listed(parsed.Body)
                    : ImportableListing.Refused,
            async (files, attachCt) => (await ContainedAsync(
                    () => target.Instance.AttachOwnedFilesAsync(
                        files, attachCt),
                    target,
                    _log,
                    attachCt).ConfigureAwait(false))
                is { } attached
                && MonitoringProjector.Accepted(attached) == MonitorRefusalKind.None);

    private static Func<string, CancellationToken, Task<AddressedFolder>> AddressingThrough(
        MonitoringTarget target, IFolderAddressPort addressing)
    {
        var aimed = new FolderAddressTarget(target.Binding, target.Instance);

        return (folder, addressCt) => addressing.AddressAsync(aimed, folder, addressCt);
    }

    // Read on the route and again when the run starts. The two are minutes apart, and the pair
    // decides whether every matched file is linked, duplicated in full, or renamed out of the
    // folder it was linked into.
    private async Task<ReflectOwnedDecision> ReflectOwnedDecisionAsync(
        MonitoringTarget target, CancellationToken ct)
    {
        var linking = await ContainedAsync(
            () => target.Instance.ReadHardlinkSettingAsync(ct),
            target,
            _log,
            ct).ConfigureAwait(false);

        if (!ReflectOwnedPlanner.NeedsTheNamingReading(linking?.Body))
        {
            return ReflectOwnedPlanner.Decide(linking?.Body, null);
        }

        var naming = await ContainedAsync(
            () => target.Instance.ReadNamingSettingsAsync(ct),
            target,
            _log,
            ct).ConfigureAwait(false);

        return ReflectOwnedPlanner.Decide(linking?.Body, naming?.Body);
    }
}
