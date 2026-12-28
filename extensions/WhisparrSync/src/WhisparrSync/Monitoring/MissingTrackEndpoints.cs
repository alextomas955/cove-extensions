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
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

internal sealed class MissingTrackEndpoints(
    WhisparrTargets targets,
    EntityIdentityPort identities,
    EntityMonitoring monitoring,
    NewReleasesPresses newReleases,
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

        if (target.Source is not { } source)
        {
            return TypedResults.Ok(TrackAnswer(target.SourceRefusal));
        }

        // A performer that is to want new releases is tracked first, which is the first step of the
        // job that does the rest.
        MonitorScope? scope = request.Mode is MissingEntryMode.TrackOnly ? null : ScopeOf(request.Mode);
        var listsFirst = scope is { } asked && EntityMonitoring.ListsOlderScenesFirst(entityKind, asked);
        if (entityKind is WhisparrEntityKind.Performer && !listsFirst)
        {
            await newReleases.ChooseOtherwiseAsync(coveId, ct).ConfigureAwait(false);
        }

        return TypedResults.Ok(
            scope is null || listsFirst
                ? await TrackEntityAsync(
                    entityKind,
                    coveId,
                    target,
                    source,
                    EnqueueNextAsync,
                    ct).ConfigureAwait(false)
                : await MonitorEntityForItsCatalogueAsync(entityKind, coveId, scope.Value, target, ct)
                    .ConfigureAwait(false));

        async Task<string?> EnqueueNextAsync()
        {
            if (listsFirst)
            {
                return await MonitorNewReleasesJob.EnqueueAsync(jobs, newReleases, coveId, ct).ConfigureAwait(false);
            }

            await LinkEntityFilesJob.EnqueueAsync(jobs, entityKind, coveId, markListed: false, ct)
                .ConfigureAwait(false);
            return null;
        }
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
        var (view, listedScenesUnmarked, _) = await monitoring.MonitorAsync(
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
            await LinkEntityFilesJob.EnqueueAsync(jobs, kind, coveId, listedScenesUnmarked, ct)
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

    // Adds the entity so Whisparr tracks its catalogue and wants none of it. An entity Whisparr
    // already holds is turned into a tracked one. The job then links the files in the library, so
    // Whisparr does not list the scenes the user has as missing.
    private async Task<MissingTrackResult>
        TrackEntityAsync(
            WhisparrEntityKind entityKind,
            int coveId,
            WhisparrTarget target,
            MetadataSource source,
            Func<Task<string?>> enqueueNext,
            CancellationToken ct)
    {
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
            return TrackAnswer(refusal) with
            {
                JobId = refusal is RefusalKind.None ? await enqueueNext().ConfigureAwait(false) : null,
            };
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

        // What is held predates the entity, and would answer that Whisparr still has nothing.
        cache.Forget();
        return TrackAnswer(RefusalKind.None) with { JobId = await enqueueNext().ConfigureAwait(false) };
    }

    // Whisparr reads a held entity's catalogue by itself only on its daily refresh, so it is asked
    // to read it now.
    private static async Task<RefusalKind> TrackHeldEntityAsync(
        WhisparrEntityKind kind,
        EntityOnInstance held,
        WhisparrTarget target,
        CancellationToken ct)
    {
        if (held.ReadsCatalogue == true)
        {
            return RefusalKind.None;
        }

        if (held.EntityId is not { } entityId)
        {
            return RefusalKind.InstanceRefused;
        }

        var answered = target.Counted(
            await target.Instance.TrackHeldEntityAsync(kind, entityId, ct).ConfigureAwait(false));
        var refusal = Refusal.OfWrite(answered);
        if (refusal is RefusalKind.None)
        {
            target.Counted(
                await target.Instance.RefreshCatalogueAsync(kind, entityId, ct).ConfigureAwait(false));
        }

        return refusal;
    }
}
