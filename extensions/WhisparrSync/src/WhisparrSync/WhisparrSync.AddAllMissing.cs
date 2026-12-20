using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapAddAllMissingEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(AddAllMissingRoute,
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrAccess whisparr, IEntityIdentityPort identities,
             BackgroundWork work, CancellationToken ct)
                => AddAllMissingEntityAsync(
                    route, principal, whisparr, identities, work, ct))
            .WithName("WhisparrSyncAddAllMissing")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();
    }

    // Takes no body: the entity comes from the route and every outbound value is read from the
    // library's own rows or the instance's record of the entity. Enqueued rather than awaited, so no
    // caller holds a request thread for the length of an entity's catalogue.
    internal async Task<Results<Ok<AddAllMissingEnqueued>, Accepted<AddAllMissingEnqueued>, BadRequest, ForbiddenProblem>>
        AddAllMissingEntityAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            IEntityIdentityPort identities,
            BackgroundWork work,
            CancellationToken ct)
    {
        var (_, scopes, _) = work;

        var (_, coveId) = route;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadEntity(route, out var entityKind)
            || !MonitorsKind(entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { } target)
        {
            return TypedResults.Ok(new AddAllMissingEnqueued(null, MonitorRefusalKind.NotConfigured));
        }

        var resolved = await ResolveAddAllMissingAsync(
            entityKind,
            coveId,
            target,
            identities,
            EntityRootThrough(scopes, target, FilesOfEntity(entityKind, coveId)),
            ct).ConfigureAwait(false);
        if (resolved.Aiming is null)
        {
            return TypedResults.Ok(new AddAllMissingEnqueued(null, resolved.Refusal));
        }

        return TypedResults.Accepted(
            (string?)null,
            new AddAllMissingEnqueued(
                await EnqueueAddAllMissingAsync(work, entityKind, coveId, ct).ConfigureAwait(false),
                MonitorRefusalKind.None));
    }

    // Aiming is null on a refusal, and Refusal then says why.
    private sealed record AddAllMissingResolution(
        AddAllMissingAiming? Aiming, MonitorRefusalKind Refusal);

    // Reached from the route and again when the run starts, minutes apart. The values it reads are
    // the instance's own and may change in between, so both paths resolve through this one method.
    private async Task<AddAllMissingResolution> ResolveAddAllMissingAsync(
        WhisparrEntityKind kind,
        int coveId,
        MonitoringTarget target,
        IEntityIdentityPort identities,
        Func<AddDefaults, CancellationToken, Task<AddDefaultsResolution>> composeAdd,
        CancellationToken ct)
    {
        if (target.Source is not { } source)
        {
            return new AddAllMissingResolution(null, MonitorRefusalKind.InstanceRefused);
        }

        var reading = await ReadHeldEntityAsync(kind, coveId, target, identities, _log, ct)
            .ConfigureAwait(false);
        if (reading.Held is not { } held)
        {
            return new AddAllMissingResolution(null, reading.Refusal);
        }

        // Composed once for the run rather than once per scene. The agreement is cached per library
        // root, but a per-scene composition would still repeat the counts for every scene in a page.
        var defaults = await ReadAddDefaultsAsync(target, _log, composeAdd, ct).ConfigureAwait(false);
        if (defaults?.Defaults is not { } composeWith)
        {
            return new AddAllMissingResolution(
                null, defaults?.Refusal ?? MonitorRefusalKind.InstanceRefused);
        }

        return new AddAllMissingResolution(
            new AddAllMissingAiming(
                source,
                (foreignId, registerCt) =>
                {
                    target.Unanswered.ThrowIfStopped();
                    return ContainedAsync(
                        () => target.Instance.AddSceneAsync(
                            foreignId, monitored: false, composeWith, registerCt),
                        target,
                        _log,
                        registerCt);
                },
                async refreshCt =>
                {
                    await ContainedAsync(
                        () => target.Instance.RefreshCatalogueAsync(
                            kind, held.EntityId, refreshCt),
                        target,
                        _log,
                        refreshCt).ConfigureAwait(false);
                }),
            MonitorRefusalKind.None);
    }

    // Exclusive because two entities can name one scene, a video carrying a studio and its
    // performers at once, so overlapping runs would offer the same scene twice.
    private async Task<string> EnqueueAddAllMissingAsync(
        BackgroundWork work, WhisparrEntityKind kind, int coveId, CancellationToken ct)
    {
        var (jobs, scopes, names) = work;
        var entity = await OneEntityAsync(names, kind, coveId, ct).ConfigureAwait(false);

        return jobs.Enqueue(
            OwnJobTypePrefix + AddAllMissingJob.JobId,
            $"[{Name}] Add my scenes, {entity}",
            (progress, ct) => RunAddAllMissingAsync(kind, coveId, scopes, progress, ct),
            exclusive: true);
    }
}
