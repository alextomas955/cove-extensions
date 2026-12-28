using Cove.Core.Auth;
using Cove.Plugins;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Adding;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Setup;

namespace WhisparrSync.Monitoring;

internal sealed class MonitoringEndpoints(
    WhisparrTargets targets,
    EntityMonitoring monitoring,
    HeldEntityReader entities,
    NewReleasesPresses newReleases,
    EntityJobs jobs,
    IExtensionServiceScopeFactory scopes)
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/entity/{kind}/{coveId}/monitoring",
            ([AsParameters] EntityRoute route, MonitoringEndpoints routes, CancellationToken ct)
                => routes.ReadAsync(route, ct))
            .WithName("WhisparrSyncGetMonitoring")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Read);

        endpoints.MapPost("/entity/{kind}/{coveId}/monitor",
            ([AsParameters] EntityRoute route, MonitorEntityRequest request,
             MonitoringEndpoints routes, CancellationToken ct)
                => routes.MonitorAsync(route, request, ct))
            .WithName("WhisparrSyncMonitor")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/unmonitor",
            ([AsParameters] EntityRoute route, MonitoringEndpoints routes, CancellationToken ct)
                => routes.UnmonitorAsync(route, ct))
            .WithName("WhisparrSyncUnmonitor")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/search-all-monitored",
            ([AsParameters] EntityRoute route, MonitoringEndpoints routes, CancellationToken ct)
                => routes.SearchAllMonitoredAsync(route, ct))
            .WithName("WhisparrSyncSearchAllMonitored")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

        endpoints.MapPost("/entity/{kind}/{coveId}/scope",
            ([AsParameters] EntityRoute route, MonitorEntityRequest request,
             MonitoringEndpoints routes, CancellationToken ct)
                => routes.SetScopeAsync(route, request, ct))
            .WithName("WhisparrSyncSetMonitorScope")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // Read from Whisparr every time. A stored row per entity would grow with the library.
    private async Task<Results<Ok<EntityMonitoringView>, BadRequest>>
        ReadAsync(EntityRoute route, CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!RouteInput.TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(EntityMonitoringView.Refused(entityKind, RefusalKind.NotConfigured));
        }

        var reading = await monitoring.ReadAsync(entityKind, coveId, target, ct)
            .ConfigureAwait(false);

        return TypedResults.Ok(reading);
    }

    // The identity comes first, so a refusal costs no request. The entity comes before the add
    // defaults, because one Whisparr holds keeps its own. The linking job is enqueued, because
    // awaiting it would make the click as long as the entity. A performer's new releases are a job
    // from the start, and the answer is the state it has until then.
    private async Task<Results<Ok<EntityMonitoringView>, BadRequest>>
        MonitorAsync(EntityRoute route, MonitorEntityRequest request, CancellationToken ct)
    {
        var (_, coveId) = route;

        ArgumentNullException.ThrowIfNull(request);

        if (!RouteInput.TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(EntityMonitoringView.Refused(entityKind, RefusalKind.NotConfigured));
        }

        var scope = request.Scope ?? MonitorScope.FutureScenes;
        if (EntityMonitoring.ListsOlderScenesFirst(entityKind, scope))
        {
            return TypedResults.Ok(await newReleases.OpenAsync(
                [coveId],
                async press =>
                {
                    var before = await monitoring.ReadAsync(entityKind, coveId, target, ct).ConfigureAwait(false);
                    return before.Refusal.Kind is RefusalKind.None
                        ? before with
                        {
                            JobId = await MonitorNewReleasesJob.EnqueueAsync(jobs, press, coveId, ct)
                                .ConfigureAwait(false),
                        }
                        : before;
                },
                view => view.JobId).ConfigureAwait(false));
        }

        var entity = new MonitoredEntity(entityKind, coveId);
        var (view, listedScenesUnmarked, _) = await newReleases.ChooseOtherwiseAsync(
            entityKind,
            coveId,
            choiceCt => monitoring.MonitorAsync(
                entity,
                target,
                scope,
                addCt => AddDefaultsResolver.ForEntityInRequestAsync(scopes, target, entity, addCt),
                choiceCt),
            resolution => resolution.View.Refusal.Kind,
            ct).ConfigureAwait(false);

        // Enqueued here and not in EntityMonitoring, which a selection reaches too: a selection of
        // a thousand entities must not become a thousand jobs. Not the caller's token: a browser that
        // leaves after Whisparr took the choice would lose the linking.
        if (view is { Refusal.Kind: RefusalKind.None, Monitored: true })
        {
            view = view with
            {
                JobId = await LinkEntityFilesJob.EnqueueAsync(
                    jobs, entityKind, coveId, listedScenesUnmarked, CancellationToken.None).ConfigureAwait(false),
            };
        }

        return TypedResults.Ok(view);
    }

    // Setting the flag false changes nothing already wanted. An entity Whisparr does not hold is
    // already not monitored, so that answers the state and sends nothing.
    private async Task<Results<Ok<EntityMonitoringView>, BadRequest>>
        UnmonitorAsync(EntityRoute route, CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!RouteInput.TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(EntityMonitoringView.Refused(entityKind, RefusalKind.NotConfigured));
        }

        var unmonitored = await newReleases.ChooseOtherwiseAsync(
            entityKind,
            coveId,
            choiceCt => monitoring.UnmonitorAsync(entityKind, coveId, target, choiceCt),
            resolution => resolution.View.Refusal.Kind,
            ct).ConfigureAwait(false);
        return TypedResults.Ok(unmonitored.View);
    }

    // Uses the user's bandwidth and disk. It takes no body, so no field can bind to a permissive
    // default. The entity is read first, so one Whisparr does not hold is refused and nothing is
    // sent.
    private async Task<Results<Ok<EntityMonitoringView>, BadRequest>>
        SearchAllMonitoredAsync(EntityRoute route, CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!RouteInput.TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(EntityMonitoringView.Refused(entityKind, RefusalKind.NotConfigured));
        }

        var reading = await entities.ReadAsync(entityKind, coveId, target, ct)
            .ConfigureAwait(false);

        if (reading.Value is not { } held)
        {
            return TypedResults.Ok(EntityMonitoring.NotHeldBecause(entityKind, reading.Refusal, target));
        }

        // Read before the search, because a search never changes the flag.
        var state = held.State;
        var searched = target.Counted(
            await target.Instance.SearchMonitoredAsync(entityKind, [held.EntityId], ct).ConfigureAwait(false));

        return TypedResults.Ok(searched.Taken
            ? EntityMonitoringView.State(entityKind, present: true, state.Monitored, state.ScopeInForce)
            : EntityMonitoringView.Refused(entityKind, Refusal.OfWrite(searched)));
    }

    // For a studio alone. A performer changes its scope with the monitor route, because it takes
    // more than a date.
    //
    // The flag stays as Whisparr reports it, because widening a scope does not monitor the entity.
    //
    // A monitored studio set to its whole back catalogue starts the same job as a monitor at that
    // scope, because Whisparr leaves the scenes it already lists unmonitored either way.
    private async Task<Results<Ok<EntityMonitoringView>, BadRequest>>
        SetScopeAsync(EntityRoute route, MonitorEntityRequest request, CancellationToken ct)
    {
        var (_, coveId) = route;

        ArgumentNullException.ThrowIfNull(request);

        if (!RouteInput.TryReadEntity(route, out var entityKind)
            || entityKind is not WhisparrEntityKind.Studio
            || request.Scope is not { } scope)
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(EntityMonitoringView.Refused(entityKind, RefusalKind.NotConfigured));
        }

        var view = await monitoring.ChangeHeldAsync(entityKind, coveId, target, Scoping, ct)
            .ConfigureAwait(false);
        if (view is
            {
                Refusal.Kind: RefusalKind.None, Monitored: true, Scope: MonitorScope.AllScenes,
            })
        {
            view = view with
            {
                JobId = await LinkEntityFilesJob.EnqueueAsync(
                    jobs, entityKind, coveId, markListed: true, ct).ConfigureAwait(false),
            };
        }

        return TypedResults.Ok(view);

        async Task<EntityMonitoringView> Scoping(HeldEntity held, CancellationToken changeCt)
        {
            var monitored = held.State.Monitored;
            var applied = target.Counted(
                await target.Instance.SetStudioScopeAsync(held.EntityId, scope, changeCt).ConfigureAwait(false));

            // The scope just applied, not one read back. An entity that is not monitored has no
            // scope in force.
            MonitorScope? inForce = monitored ? scope : null;

            return applied.Taken
                ? EntityMonitoringView.State(entityKind, present: true, monitored, inForce)
                : EntityMonitoringView.Refused(entityKind, Refusal.OfWrite(applied));
        }
    }
}
