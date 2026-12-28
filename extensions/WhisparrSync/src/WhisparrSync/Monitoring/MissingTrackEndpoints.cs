using System.Diagnostics;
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
using WhisparrSync.Missing;
using WhisparrSync.Setup;

namespace WhisparrSync.Monitoring;

internal sealed class MissingTrackEndpoints(
    WhisparrTargets targets,
    EntityMonitoring monitoring,
    EntityJobs jobs,
    IExtensionServiceScopeFactory scopes,
    InstanceCatalogueCache cache)
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/missing/track",
            ([AsParameters] EntityRoute route, MissingEntryRequest request,
             MissingTrackEndpoints routes, CancellationToken ct)
                => routes.AddEntityAsync(route, request, ct))
            .WithName("WhisparrSyncTrackMissingEntry")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // Whisparr lists nothing for an entity it has never been told about, so the tab stays empty
    // until this adds it. The mode decides what the entity wants from the start.
    private async Task<Results<Ok<MissingTrackResult>, BadRequest>>
        AddEntityAsync(EntityRoute route, MissingEntryRequest request, CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!RouteInput.TryReadEntity(route, out var entityKind))
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(TrackAnswer(RefusalKind.NotConfigured));
        }

        // Not the request's token: a browser that leaves after Whisparr took the add would lose the
        // job that follows.
        return TypedResults.Ok(await (request.Mode is MissingEntryMode.TrackOnly
            ? TrackEntityAsync(entityKind, coveId, target, CancellationToken.None)
            : MonitorEntityForItsCatalogueAsync(
                entityKind, coveId, ScopeOf(request.Mode), target, CancellationToken.None)).ConfigureAwait(false));
    }

    // The operation and the linking job of the entity's monitor button, so the two cannot behave
    // differently.
    private async Task<MissingTrackResult> MonitorEntityForItsCatalogueAsync(
        WhisparrEntityKind kind,
        int coveId,
        MonitorScope scope,
        WhisparrTarget target,
        CancellationToken ct)
    {
        var entity = new MonitoredEntity(kind, coveId);
        var (view, _) = await monitoring.MonitorAsync(
            entity,
            target,
            scope,
            addCt => AddDefaultsResolver.ForEntityInRequestAsync(scopes, target, entity, addCt),
            ct).ConfigureAwait(false);

        if (view.Refusal.Kind is not RefusalKind.None)
        {
            if (view.Refusal.Kind is RefusalKind.InstanceDidNotReportTheChange)
            {
                cache.Forget();
            }

            return TrackAnswer(view.Refusal);
        }

        if (view.Monitored)
        {
            await LinkEntityFilesJob.EnqueueAsync(jobs, kind, coveId, scope is MonitorScope.AllScenes, ct)
                .ConfigureAwait(false);
        }

        cache.Forget();
        return TrackAnswer(RefusalKind.None);
    }

    private static MonitorScope ScopeOf(MissingEntryMode mode)
        => mode switch
        {
            MissingEntryMode.MonitorNewReleases => MonitorScope.FutureScenes,
            MissingEntryMode.MonitorAllScenes => MonitorScope.AllScenes,
            MissingEntryMode.TrackOnly
                => throw new ArgumentException("Tracking names no monitor scope.", nameof(mode)),
            _ => throw new UnreachableException(),
        };

    private static MissingTrackResult TrackAnswer(Refusal refusal)
        => new(TrackOutcomeOf(refusal.Kind), refusal);

    private static MissingTrackOutcome TrackOutcomeOf(RefusalKind refusal)
    {
        if (refusal is RefusalKind.None)
        {
            return MissingTrackOutcome.Added;
        }

        return refusal is RefusalKind.InstanceDidNotReportTheChange
            ? MissingTrackOutcome.NotConfirmed
            : MissingTrackOutcome.NotAdded;
    }

    // The job then links the files in the library, so Whisparr does not list the scenes the user has
    // as missing.
    private async Task<MissingTrackResult> TrackEntityAsync(
        WhisparrEntityKind kind,
        int coveId,
        WhisparrTarget target,
        CancellationToken ct)
    {
        var entity = new MonitoredEntity(kind, coveId);
        var refusal = await monitoring.TrackAsync(
            entity,
            target,
            addCt => AddDefaultsResolver.ForEntityInRequestAsync(scopes, target, entity, addCt),
            ct).ConfigureAwait(false);

        // What is held can predate the entity, and would answer that Whisparr still has nothing.
        cache.Forget();
        if (refusal.Kind is RefusalKind.None)
        {
            await LinkEntityFilesJob.EnqueueAsync(jobs, kind, coveId, markListed: false, ct).ConfigureAwait(false);
        }

        return TrackAnswer(refusal);
    }
}
