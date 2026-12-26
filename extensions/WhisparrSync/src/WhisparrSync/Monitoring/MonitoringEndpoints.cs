using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Adding;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Refusals;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

/// <summary>The routes that read and change whether Whisparr monitors one studio or performer.</summary>
internal static class MonitoringEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/entity/{kind}/{coveId}/monitoring",
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrTargets targets, EntityMonitoring monitoring,
             CancellationToken ct)
                => ReadEntityMonitoringAsync(
                    route, principal, targets, monitoring, ct))
            .WithName("WhisparrSyncGetMonitoring")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);

        endpoints.MapPost("/entity/{kind}/{coveId}/monitor",
            ([AsParameters] EntityRoute route, MonitorEntityRequest request,
             ICurrentPrincipalAccessor principal, WhisparrTargets targets, MissingEntryAccess entry,
             EntityMonitoring monitoring, CancellationToken ct)
                => MonitorEntityAsync(
                    route, request, principal, targets, entry, monitoring, ct))
            .WithName("WhisparrSyncMonitor")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/unmonitor",
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrTargets targets, EntityMonitoring monitoring,
             CancellationToken ct)
                => UnmonitorEntityAsync(
                    route, principal, targets, monitoring, ct))
            .WithName("WhisparrSyncUnmonitor")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/search-all-monitored",
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrTargets targets, HeldEntityReader entities,
             CancellationToken ct)
                => SearchAllMonitoredEntityAsync(
                    route, principal, targets, entities, ct))
            .WithName("WhisparrSyncSearchAllMonitored")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/scope",
            ([AsParameters] EntityRoute route, MonitorEntityRequest request,
             ICurrentPrincipalAccessor principal, WhisparrTargets targets, MissingEntryAccess entry,
             EntityMonitoring monitoring, CancellationToken ct)
                => SetMonitorScopeAsync(
                    route, request, principal, targets, entry, monitoring, ct))
            .WithName("WhisparrSyncSetMonitorScope")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // Live on every read, holding nothing: no cache and no stored per-entity row, which would be a
    // table growing with the library.
    //
    // The read tier, checked before the store, so a principal without it causes no read.
    private static async Task<Results<Ok<EntityMonitoringView>, BadRequest, ForbiddenProblem>>
        ReadEntityMonitoringAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            EntityMonitoring monitoring,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!RoutePermissions.MayRead(principal))
        {
            return new ForbiddenProblem();
        }

        if (!RouteInput.TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(EntityMonitoringView.NotConfigured(entityKind));
        }

        var reading = await monitoring.ReadAsync(entityKind, coveId, target, ct)
            .ConfigureAwait(false);

        return TypedResults.Ok(reading);
    }

    // The body carries a scope and nothing else: the entity comes from the stored identity row, so
    // an identifier in the body reaches nothing. The gate is checked before the body is read.
    //
    // Order: identity, so a refusal costs no request; then the entity, because one the instance
    // holds keeps its own add defaults and reading them would invite sending them over a user's
    // values; then the defaults. An accepted monitor enqueues the reflect-owned run rather than
    // awaiting it, which would make the click as long as the entity.
    private static async Task<Results<Ok<EntityMonitoringView>, BadRequest, ForbiddenProblem>>
        MonitorEntityAsync(
            EntityRoute route,
            MonitorEntityRequest request,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            MissingEntryAccess entry,
            EntityMonitoring monitoring,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        if (!RouteInput.TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(EntityMonitoringView.NotConfigured(entityKind));
        }

        var entity = new MonitoredEntity(entityKind, coveId);
        var (view, listedScenesUnmarked, _) = await monitoring.MonitorAsync(
            entity,
            target,
            request.Scope ?? MonitorScope.FutureScenes,
            addCt => AddDefaultsResolver.ForEntityInRequestAsync(entry.Scopes, target, entity, addCt),
            ct).ConfigureAwait(false);

        // Enqueued here and not in the resolved member the bulk path also reaches: a selection of a
        // thousand entities must not become a thousand background runs.
        if (view is { Refusal: MonitorRefusalKind.None, Monitored: true })
        {
            view = view with
            {
                JobId = await LinkEntityFilesJob.EnqueueAsync(
                    entry.Jobs, entityKind, coveId, listedScenesUnmarked, ct).ConfigureAwait(false),
            };
        }

        return TypedResults.Ok(view);
    }

    // No body: which entity is named by the route, and the identifier the instance is given comes
    // from the stored identity row, so a refusal happens before any outbound request.
    //
    // Setting the flag false governs what a later catalogue addition does and retracts nothing
    // already wanted. An entity the instance does not hold is already not monitored, so that answers
    // the current state rather than a refusal and nothing is sent.
    private static async Task<Results<Ok<EntityMonitoringView>, BadRequest, ForbiddenProblem>>
        UnmonitorEntityAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            EntityMonitoring monitoring,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        if (!RouteInput.TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(EntityMonitoringView.NotConfigured(entityKind));
        }

        var unmonitored = await monitoring.UnmonitorAsync(entityKind, coveId, target, ct)
            .ConfigureAwait(false);
        return TypedResults.Ok(unmonitored.View);
    }

    // Spends the reader's bandwidth and disk. It takes no body, so no field can bind to a permissive
    // default; the entity comes from the route segment and the instance's id from the stored
    // identity row. The entity is read first, so one the instance does not hold refuses instead of
    // sending.
    private static async Task<Results<Ok<EntityMonitoringView>, BadRequest, ForbiddenProblem>>
        SearchAllMonitoredEntityAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            HeldEntityReader entities,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        if (!RouteInput.TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(EntityMonitoringView.NotConfigured(entityKind));
        }

        // The outbound identifier is resolved server-side from the stored rows, and nothing a caller
        // supplied reaches it.
        var reading = await entities.ReadAsync(entityKind, coveId, target, ct)
            .ConfigureAwait(false);

        if (reading.Value is not { } held)
        {
            return TypedResults.Ok(EntityMonitoring.NotHeldBecause(entityKind, reading.Refusal, target));
        }

        // Read before the search and answered after it: a search changes what the instance goes
        // looking for and never the flag, so reporting the flag the search itself set would report
        // something that did not happen.
        var state = held.State;
        var searched = target.Counted(
            await target.Instance.SearchMonitoredAsync(entityKind, [held.EntityId], ct).ConfigureAwait(false));

        return TypedResults.Ok(searched.Taken
            ? EntityMonitoringView.State(entityKind, present: true, state.Monitored, state.ScopeInForce)
            : EntityMonitoringView.Refused(entityKind, Refusal.OfWrite(searched)));
    }

    // A kind expressing no scope answers a bad request rather than a refusal: the field a scope is
    // carried in exists on one resource only, so a scope named for any other kind is a request the
    // contract cannot express.
    //
    // The flag is left as the instance reports it. Widening a scope is not the same gesture as
    // monitoring, so reporting a monitored state the caller did not ask for would report something
    // that did not happen.
    //
    // A monitored studio set to its whole back catalogue starts the run a monitor at that scope
    // starts, because the instance leaves the scenes it already lists unmonitored either way.
    private static async Task<Results<Ok<EntityMonitoringView>, BadRequest, ForbiddenProblem>>
        SetMonitorScopeAsync(
            EntityRoute route,
            MonitorEntityRequest request,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            MissingEntryAccess entry,
            EntityMonitoring monitoring,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        if (!RouteInput.TryReadEntity(route, out var entityKind)
            || !EntityMonitoring.ExpressesAScope(entityKind)
            || request.Scope is not { } scope)
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(EntityMonitoringView.NotConfigured(entityKind));
        }

        var view = await monitoring.ChangeHeldAsync(entityKind, coveId, target, Scoping, ct)
            .ConfigureAwait(false);
        if (view is
            {
                Refusal: MonitorRefusalKind.None, Monitored: true, Scope: MonitorScope.AllScenes,
            })
        {
            view = view with
            {
                JobId = await LinkEntityFilesJob.EnqueueAsync(
                    entry.Jobs, entityKind, coveId, markListed: true, ct).ConfigureAwait(false),
            };
        }

        return TypedResults.Ok(view);

        async Task<EntityMonitoringView> Scoping(
            int entityId, bool monitored, CancellationToken changeCt)
        {
            var applied = target.Counted(
                await target.Instance.SetStudioScopeAsync(entityId, scope, changeCt).ConfigureAwait(false));

            // The scope just applied, not one read back. An entity nothing monitors has no scope in
            // force whatever was written, so that answers none.
            MonitorScope? inForce = monitored ? scope : null;

            return applied.Taken
                ? EntityMonitoringView.State(entityKind, present: true, monitored, inForce)
                : EntityMonitoringView.Refused(entityKind, Refusal.OfWrite(applied));
        }
    }
}
