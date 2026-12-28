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

        // A performer that is to want new releases is tracked first, which is the first step of the
        // job that does the rest.
        MonitorScope? scope = request.Mode is MissingEntryMode.TrackOnly ? null : ScopeOf(request.Mode);
        var listsFirst = scope is { } asked && EntityMonitoring.ListsOlderScenesFirst(entityKind, asked);
        // Not the request's token: a browser that leaves after Whisparr took the add would lose the
        // job that follows.
        return TypedResults.Ok(listsFirst
            ? await newReleases.OpenAsync(
                [coveId],
                press => TrackEntityAsync(
                    entityKind,
                    coveId,
                    target,
                    (write, writeCt) => newReleases.WriteAsync(press, coveId, write, writeCt),
                    async nextCt => await MonitorNewReleasesJob.EnqueueAsync(jobs, press, coveId, nextCt)
                        .ConfigureAwait(false),
                    CancellationToken.None),
                result => result.JobId).ConfigureAwait(false)
            : await newReleases.ChooseOtherwiseAsync(
                entityKind, coveId, AddAsync, result => result.Refusal.Kind, ct).ConfigureAwait(false));

        Task<MissingTrackResult> AddAsync(CancellationToken addCt)
            => scope is { } monitored
                ? MonitorEntityForItsCatalogueAsync(entityKind, coveId, monitored, target, addCt)
                : TrackEntityAsync(
                    entityKind, coveId, target, (write, writeCt) => write(writeCt), LinkFilesAsync, addCt);

        async Task<string?> LinkFilesAsync(CancellationToken nextCt)
        {
            await LinkEntityFilesJob.EnqueueAsync(jobs, entityKind, coveId, markListed: false, nextCt)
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

    // The job then links the files in the library, so Whisparr does not list the scenes the user has
    // as missing.
    private async Task<MissingTrackResult> TrackEntityAsync(
        WhisparrEntityKind kind,
        int coveId,
        WhisparrTarget target,
        Func<Func<CancellationToken, Task<RefusalKind>>, CancellationToken, Task<RefusalKind>> writeHeld,
        Func<CancellationToken, Task<string?>> enqueueNext,
        CancellationToken ct)
    {
        var entity = new MonitoredEntity(kind, coveId);
        var refusal = await monitoring.TrackAsync(
            entity,
            target,
            addCt => AddDefaultsResolver.ForEntityInRequestAsync(scopes, target, entity, addCt),
            writeHeld,
            ct).ConfigureAwait(false);

        // What is held can predate the entity, and would answer that Whisparr still has nothing.
        cache.Forget();
        return TrackAnswer(refusal) with
        {
            JobId = refusal.Kind is RefusalKind.None ? await enqueueNext(ct).ConfigureAwait(false) : null,
        };
    }
}
