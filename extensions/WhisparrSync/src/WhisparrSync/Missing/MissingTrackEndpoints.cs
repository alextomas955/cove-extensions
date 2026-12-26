using System.Diagnostics;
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
using WhisparrSync.Identity;
using WhisparrSync.Linking;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

/// <summary>The route that adds one studio or performer from its Missing tab.</summary>
internal static class MissingTrackEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/missing/track",
            ([AsParameters] EntityRoute route, MissingEntryRequest request,
             ICurrentPrincipalAccessor principal, WhisparrTargets targets, MissingEntryAccess entry,
             EntityMonitoring monitoring, CancellationToken ct)
                => AddEntityAsync(route, request, principal, targets, entry, monitoring, ct))
            .WithName("WhisparrSyncTrackMissingEntry")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // What a reader is missing is composed from the instance's own list, and an instance lists
    // nothing for an entity it has never been told about. The mode decides what the entity arrives
    // wanting.
    private static async Task<Results<Ok<MissingTrackResult>, BadRequest, ForbiddenProblem>>
        AddEntityAsync(
            EntityRoute route,
            MissingEntryRequest request,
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

        if (!RouteInput.TryReadEntity(route, out var entityKind)
            || (request.Mode is MissingEntryMode.MonitorNewReleases && !EntityMonitoring.ExpressesAScope(entityKind)))
        {
            return TypedResults.BadRequest();
        }

        if (await targets.ResolveAsync(ct).ConfigureAwait(false) is not { } target)
        {
            return TypedResults.Ok(TrackAnswer(MonitorRefusalKind.NotConfigured));
        }

        // No source read means no identifier can be chosen, so nothing was sent.
        if (target.Source is not { } source)
        {
            return TypedResults.Ok(TrackAnswer(target.SourceRefusal));
        }

        return TypedResults.Ok(
            request.Mode is MissingEntryMode.TrackOnly
                ? await TrackEntityAsync(entityKind, coveId, target, source, entry, ct)
                    .ConfigureAwait(false)
                : await MonitorEntityForItsCatalogueAsync(
                    entityKind, coveId, ScopeOf(request.Mode), target, entry, monitoring, ct)
                    .ConfigureAwait(false));
    }

    // The same operation the entity monitor button is carried out by, followed by the same
    // reflect-owned run, so the two cannot come to behave differently for one gesture.
    private static async Task<MissingTrackResult> MonitorEntityForItsCatalogueAsync(
        WhisparrEntityKind kind,
        int coveId,
        MonitorScope scope,
        WhisparrTarget target,
        MissingEntryAccess entry,
        EntityMonitoring monitoring,
        CancellationToken ct)
    {
        var (_, jobs, scopes, cache, _) = entry;

        var entity = new MonitoredEntity(kind, coveId);
        var (view, listedScenesUnmarked, _) = await monitoring.MonitorAsync(
            entity,
            target,
            scope,
            addCt => AddDefaultsResolver.ForEntityInRequestAsync(scopes, target, entity, addCt),
            ct).ConfigureAwait(false);

        if (view.Refusal is not MonitorRefusalKind.None)
        {
            if (view.Refusal is MonitorRefusalKind.InstanceDidNotReportTheChange)
            {
                cache.Forget();
            }

            return TrackAnswer(
                new(view.Refusal, view.GoneQualityProfile, view.LibraryPath));
        }

        if (view.Monitored)
        {
            await LinkEntityFilesJob.EnqueueAsync(jobs, kind, coveId, listedScenesUnmarked, ct)
                .ConfigureAwait(false);
        }

        cache.Forget();
        return TrackAnswer(MonitorRefusalKind.None);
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
        => new(
            TrackOutcomeOf(refusal.Kind), refusal.Kind, refusal.GoneQualityProfile, refusal.LibraryPath);

    private static MissingTrackOutcome TrackOutcomeOf(MonitorRefusalKind refusal)
    {
        if (refusal is MonitorRefusalKind.None)
        {
            return MissingTrackOutcome.Added;
        }

        return refusal is MonitorRefusalKind.InstanceDidNotReportTheChange
            ? MissingTrackOutcome.NotConfirmed
            : MissingTrackOutcome.NotAdded;
    }

    // Adds the entity so the instance tracks its catalogue, wanting none of it. It is registered at
    // the root that holds most of its files, as every other add is. An entity the instance already
    // holds is turned into a tracked one where it stands. Either way the files the library already
    // holds are then linked, so the instance does not list the scenes the person owns as missing.
    private static async Task<MissingTrackResult>
        TrackEntityAsync(
            WhisparrEntityKind entityKind,
            int coveId,
            WhisparrTarget target,
            MetadataSource source,
            MissingEntryAccess entry,
            CancellationToken ct)
    {
        var (identities, jobs, scopes, cache, _) = entry;

        var identity = await identities
            .ResolveAsync(entityKind, coveId, source, ct)
            .ConfigureAwait(false);
        if (identity.Value is not { Length: > 0 } foreignId)
        {
            return TrackAnswer(identity.Refusal);
        }

        var held = target.Counted(
            await target.Instance.ReadEntityAsync(entityKind, foreignId, ct).ConfigureAwait(false));
        if (held.Value is { } state)
        {
            var refusal = await TrackHeldEntityAsync(entityKind, state, target, ct).ConfigureAwait(false);
            cache.Forget();
            if (refusal is MonitorRefusalKind.None)
            {
                await LinkEntityFilesJob.EnqueueAsync(jobs, entityKind, coveId, markListed: false, ct)
                    .ConfigureAwait(false);
            }

            return TrackAnswer(refusal);
        }

        if (!held.NotFound)
        {
            return TrackAnswer(Refusal.OfRead(held));
        }

        var read = await AddDefaultsResolver
            .ForEntityInRequestAsync(scopes, target, new MonitoredEntity(entityKind, coveId), ct)
            .ConfigureAwait(false);
        if (read.Value is not { } defaults)
        {
            return TrackAnswer(read.Refusal);
        }

        var answered = await target.Instance
            .TrackCatalogueAsync(entityKind, foreignId, defaults, ct)
            .ConfigureAwait(false);
        if (!answered.Taken)
        {
            return TrackAnswer(Refusal.OfWrite(answered));
        }

        await EntityMonitoring.RequestCatalogueReadAfterAddAsync(entityKind, answered.Value, target, ct).ConfigureAwait(false);

        // What was held predates the entity, so the next read reaches the instance rather than
        // answering that it still holds nothing.
        cache.Forget();
        await LinkEntityFilesJob.EnqueueAsync(jobs, entityKind, coveId, markListed: false, ct)
            .ConfigureAwait(false);
        return TrackAnswer(MonitorRefusalKind.None);
    }

    // The instance reads a held entity's catalogue unprompted only on its daily refresh, so it is
    // asked to read it now.
    private static async Task<MonitorRefusalKind> TrackHeldEntityAsync(
        WhisparrEntityKind kind,
        EntityOnInstance held,
        WhisparrTarget target,
        CancellationToken ct)
    {
        if (held.ReadsCatalogue == true)
        {
            return MonitorRefusalKind.None;
        }

        if (held.EntityId is not { } entityId)
        {
            return MonitorRefusalKind.InstanceRefused;
        }

        var answered = target.Counted(
            await target.Instance.TrackHeldEntityAsync(kind, entityId, ct).ConfigureAwait(false));
        var refusal = Refusal.OfWrite(answered);
        if (refusal is MonitorRefusalKind.None)
        {
            // Its answer is not read: the instance's daily refresh reads the catalogue anyway.
            target.Counted(
                await target.Instance.RefreshCatalogueAsync(kind, entityId, ct).ConfigureAwait(false));
        }

        return refusal;
    }
}
