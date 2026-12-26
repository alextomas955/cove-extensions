using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapMonitoringEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(MonitoringReadRoute,
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrAccess whisparr, IEntityIdentityPort identities,
             CancellationToken ct)
                => ReadEntityMonitoringAsync(
                    route, principal, whisparr, identities, ct))
            .WithName("WhisparrSyncGetMonitoring")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ReadPermissions);

        endpoints.MapPost(MonitorRoute,
            ([AsParameters] EntityRoute route, MonitorEntityRequest request,
             ICurrentPrincipalAccessor principal, WhisparrAccess whisparr, IEntityIdentityPort identities, BackgroundWork work, CancellationToken ct)
                => MonitorEntityAsync(
                    route, request, principal, whisparr, identities, work, ct))
            .WithName("WhisparrSyncMonitor")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(UnmonitorRoute,
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrAccess whisparr, IEntityIdentityPort identities,
             CancellationToken ct)
                => UnmonitorEntityAsync(
                    route, principal, whisparr, identities, ct))
            .WithName("WhisparrSyncUnmonitor")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(SearchAllMonitoredRoute,
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrAccess whisparr, IEntityIdentityPort identities,
             CancellationToken ct)
                => SearchAllMonitoredEntityAsync(
                    route, principal, whisparr, identities, ct))
            .WithName("WhisparrSyncSearchAllMonitored")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();

        endpoints.MapPost(MonitorScopeRoute,
            ([AsParameters] EntityRoute route, MonitorEntityRequest request,
             ICurrentPrincipalAccessor principal, WhisparrAccess whisparr, IEntityIdentityPort identities, BackgroundWork work, CancellationToken ct)
                => SetMonitorScopeAsync(
                    route, request, principal, whisparr, identities, work, ct))
            .WithName("WhisparrSyncSetMonitorScope")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();
    }

    // Live on every read, holding nothing: no cache and no stored per-entity row, which would be a
    // table growing with the library.
    //
    // The read tier, checked before the store, so a principal without it causes no read.
    internal static async Task<Results<Ok<EntityMonitoringView>, BadRequest, ForbiddenProblem>>
        ReadEntityMonitoringAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            IEntityIdentityPort identities,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        var log = whisparr.Log;

        if (!HasReadPermission(principal))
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
            return TypedResults.Ok(EntityMonitoringView.NotConfigured(entityKind));
        }

        var reading = await ReadResolvedAsync(entityKind, coveId, target, identities, log, ct)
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
    internal async Task<Results<Ok<EntityMonitoringView>, BadRequest, ForbiddenProblem>>
        MonitorEntityAsync(
            EntityRoute route,
            MonitorEntityRequest request,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            IEntityIdentityPort identities,
            BackgroundWork work,
            CancellationToken ct)
    {
        var (_, scopes, _) = work;

        var (_, coveId) = route;

        var log = whisparr.Log;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        if (!TryReadEntity(route, out var entityKind)
            || !MonitorsKind(entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { } target)
        {
            return TypedResults.Ok(EntityMonitoringView.NotConfigured(entityKind));
        }

        // The stored default rather than the instance's own, read off the load that resolved the
        // connection rather than through a second one.
        var scope = request.Scope ?? target.DefaultMonitorScope;

        // No scope reaches the performer arm: the field a future-only scope is expressed through
        // exists on the studio resource and on no other.
        var (monitoring, listedScenesUnmarked, _) = await MonitorResolvedAsync(
            new MonitoredEntity(entityKind, coveId),
            target,
            identities,
            log,
            scope,
            EntityRootThrough(scopes, target, FilesOfEntity(entityKind, coveId)),
            ct).ConfigureAwait(false);

        // Enqueued here and not in the resolved member the bulk path also reaches: a selection of a
        // thousand entities must not become a thousand background runs.
        if (monitoring is { Refusal: MonitorRefusalKind.None, Monitored: true })
        {
            monitoring = monitoring with
            {
                JobId = await EnqueueReflectOwnedAsync(
                    work, entityKind, coveId, listedScenesUnmarked, ct).ConfigureAwait(false),
            };
        }

        return TypedResults.Ok(monitoring);
    }

    // No body: which entity is named by the route, and the identifier the instance is given comes
    // from the stored identity row, so a refusal happens before any outbound request.
    //
    // Setting the flag false governs what a later catalogue addition does and retracts nothing
    // already wanted. An entity the instance does not hold is already not monitored, so that answers
    // the current state rather than a refusal and nothing is sent.
    internal static async Task<Results<Ok<EntityMonitoringView>, BadRequest, ForbiddenProblem>>
        UnmonitorEntityAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            IEntityIdentityPort identities,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        var log = whisparr.Log;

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
            return TypedResults.Ok(EntityMonitoringView.NotConfigured(entityKind));
        }

        var unmonitored = await UnmonitorResolvedAsync(entityKind, coveId, target, identities, log, ct)
            .ConfigureAwait(false);
        return TypedResults.Ok(unmonitored.View);
    }

    // Separate from the route so the bulk path reaches the same statement of the verb. Two
    // statements of one gesture is how a selection comes to behave differently from a click.
    private static async Task<MonitorResolution> UnmonitorResolvedAsync(
        WhisparrEntityKind kind,
        int coveId,
        MonitoringTarget target,
        IEntityIdentityPort identities,
        ILogger log,
        CancellationToken ct)
    {
        var alreadyUnmonitored = false;
        var view = await ChangingHeldEntityAsync(
            kind, coveId, target, identities, log, Unmonitoring, ct).ConfigureAwait(false);
        return new MonitorResolution(view, ListedScenesUnmarked: false, alreadyUnmonitored);

        async Task<EntityMonitoringView> Unmonitoring(
            HeldActing acting, int entityId, bool monitored, CancellationToken changeCt)
        {
            // Present in both arms: this runs only where the read above classified the entity as
            // held.
            if (!monitored)
            {
                alreadyUnmonitored = true;
                return EntityMonitoringView.State(kind, present: true, monitored: false, scope: null);
            }

            var flipped = await ContainedAsync(
                () => acting.SetMonitored(entityId, false, changeCt), target, log, changeCt)
                .ConfigureAwait(false);

            if (flipped is null)
            {
                return EntityMonitoringView.Refused(kind, MonitorRefusalKind.DidNotReachWhisparr);
            }

            var refused = flipped.Outcome();
            return refused != MonitorRefusalKind.None
                ? EntityMonitoringView.Refused(kind, refused)
                : EntityMonitoringView.State(kind, present: true, monitored: false, scope: null);
        }
    }

    // The only route that spends the reader's bandwidth and disk, and the only place
    // IWhisparrSearchGrabbing is obtained. It takes no body, so no field can bind to a permissive
    // default; the entity comes from the route segment and the instance's id from the stored
    // identity row. It has its own path rather than the delegate seam the monitor verbs use, which
    // can express no grabbing verb. The entity is read first, so one the instance does not hold
    // refuses instead of sending.
    internal static async Task<Results<Ok<EntityMonitoringView>, BadRequest, ForbiddenProblem>>
        SearchAllMonitoredEntityAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            IEntityIdentityPort identities,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        var log = whisparr.Log;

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
            return TypedResults.Ok(EntityMonitoringView.NotConfigured(entityKind));
        }

        // The outbound identifier is resolved server-side from the stored rows, and nothing a caller
        // supplied reaches it.
        var reading = await ReadHeldEntityAsync(entityKind, coveId, target, identities, log, ct)
            .ConfigureAwait(false);

        if (reading.Held is not { } held)
        {
            return TypedResults.Ok(
                reading.Unidentified
                    ? EntityMonitoringView.Unidentified(entityKind, reading.Refusal, target.Source)
                    : EntityMonitoringView.Refused(entityKind, reading.Refusal));
        }

        // Read before the search and answered after it: a search changes what the instance goes
        // looking for and never the flag, so reporting the flag the search itself set would report
        // something that did not happen.
        var monitored = MonitoringProjector.MonitoredIn(held.Body);

        var searched = await ContainedAsync(
            () => target.Instance.SearchMonitoredAsync(
                entityKind, [held.EntityId], ct),
            target,
            log,
            ct).ConfigureAwait(false);

        var refused = searched?.Outcome() ?? MonitorRefusalKind.DidNotReachWhisparr;
        return TypedResults.Ok(
            refused != MonitorRefusalKind.None
                    ? EntityMonitoringView.Refused(entityKind, refused)
                    : EntityMonitoringView.State(
                        entityKind,
                        present: true,
                        monitored,
                        MonitoringProjector.ScopeIn(entityKind, monitored, held.Body)));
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
    internal async Task<Results<Ok<EntityMonitoringView>, BadRequest, ForbiddenProblem>>
        SetMonitorScopeAsync(
            EntityRoute route,
            MonitorEntityRequest request,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            IEntityIdentityPort identities,
            BackgroundWork work,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        var log = whisparr.Log;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        if (!TryReadEntity(route, out var entityKind)
            || !ExpressesAScope(entityKind)
            || request.Scope is not { } scope)
        {
            return TypedResults.BadRequest();
        }

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { } target)
        {
            return TypedResults.Ok(EntityMonitoringView.NotConfigured(entityKind));
        }

        var view = await ChangingHeldEntityAsync(
                entityKind, coveId, target, identities, log, Scoping, ct)
            .ConfigureAwait(false);
        if (view is
            {
                Refusal: MonitorRefusalKind.None, Monitored: true, Scope: MonitorScope.AllScenes,
            })
        {
            view = view with
            {
                JobId = await EnqueueReflectOwnedAsync(
                    work, entityKind, coveId, markListed: true, ct).ConfigureAwait(false),
            };
        }

        return TypedResults.Ok(view);

        async Task<EntityMonitoringView> Scoping(
            HeldActing acting, int entityId, bool monitored, CancellationToken changeCt)
        {
            if (acting.SetScope is not { } setScope)
            {
                throw new InvalidOperationException(
                    $"A {entityKind} expresses no monitor scope, so this route must not reach it.");
            }

            var applied = await ContainedAsync(
                () => setScope(entityId, scope, changeCt), target, log, changeCt).ConfigureAwait(false);

            // The scope just applied, not one read back. An entity nothing monitors has no scope in
            // force whatever was written, so that answers none.
            MonitorScope? inForce = monitored ? scope : null;

            if (applied is null)
            {
                return EntityMonitoringView.Refused(entityKind, MonitorRefusalKind.DidNotReachWhisparr);
            }

            var refused = applied.Outcome();
            return refused != MonitorRefusalKind.None
                ? EntityMonitoringView.Refused(entityKind, refused)
                : EntityMonitoringView.State(entityKind, present: true, monitored, inForce);
        }
    }
}
