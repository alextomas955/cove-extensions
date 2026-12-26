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
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private static void MapAddAllMissingEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entity/{kind}/{coveId}/add-all-missing",
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             MissingEntryAccess entry, HeldEntityReader entities, CancellationToken ct)
                => AddAllMissingEntityAsync(
                    route, principal, targets, entry, entities, ct))
            .WithName("WhisparrSyncAddAllMissing")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // Takes no body: the entity comes from the route and every outbound value is read from the
    // library's own rows or the instance's record of the entity. Enqueued rather than awaited, so no
    // caller holds a request thread for the length of an entity's catalogue.
    private static async Task<Results<Ok<AddAllMissingEnqueued>, Accepted<AddAllMissingEnqueued>, BadRequest, ForbiddenProblem>>
        AddAllMissingEntityAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            MissingEntryAccess entry,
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
            return TypedResults.Ok(new AddAllMissingEnqueued(null, MonitorRefusalKind.NotConfigured));
        }

        var resolved = await ResolveAddAllMissingAsync(
            entityKind,
            coveId,
            target,
            entities,
            addCt => AddDefaultsResolver.ForEntityInRequestAsync(
                entry.Scopes, target, new MonitoredEntity(entityKind, coveId), addCt),
            ct).ConfigureAwait(false);
        if (resolved.Value is null)
        {
            return TypedResults.Ok(new AddAllMissingEnqueued(
                null,
                resolved.Refusal.Kind,
                resolved.Refusal.GoneQualityProfile,
                resolved.Refusal.LibraryPath));
        }

        return TypedResults.Accepted(
            (string?)null,
            new AddAllMissingEnqueued(
                await entry.Jobs.EnqueueAsync<AddMyScenesJob>(
                    new MonitoredEntity(entityKind, coveId),
                    AddAllMissingJob.JobId,
                    "Add my scenes",
                    (job, progress, runCt) => job.RunAsync(entityKind, coveId, progress, runCt),
                    ct).ConfigureAwait(false),
                MonitorRefusalKind.None));
    }

    // Reached from the route and again when the run starts, minutes apart. The values it reads are
    // the instance's own and may change in between, so both paths resolve through this one method.
    private static async Task<Resolved<AddAllMissingAiming>> ResolveAddAllMissingAsync(
        WhisparrEntityKind kind,
        int coveId,
        WhisparrTarget target,
        HeldEntityReader entities,
        Func<CancellationToken, Task<Resolved<AddDefaults>>> readDefaults,
        CancellationToken ct)
    {
        if (target.Source is not { } source)
        {
            return target.SourceRefusal;
        }

        var reading = await entities.ReadAsync(kind, coveId, target, ct)
            .ConfigureAwait(false);
        if (reading.Value is not { } held)
        {
            return reading.Refusal;
        }

        // Composed once for the run rather than once per scene. The agreement is cached per library
        // root, but a per-scene composition would still repeat the counts for every scene in a page.
        var defaults = await readDefaults(ct).ConfigureAwait(false);
        if (defaults.Value is not { } composeWith)
        {
            return defaults.Refusal;
        }

        var registrar = new SceneRegistrar(target);
        return new AddAllMissingAiming(
            source,
            async (foreignId, registerCt) =>
            {
                target.Unanswered.ThrowIfStopped();
                return (await registrar.AddOwnedAsync(foreignId, composeWith, folder: null, registerCt)
                    .ConfigureAwait(false)).Registration;
            },
            async refreshCt =>
            {
                target.Counted(
                    await target.Instance.RefreshCatalogueAsync(kind, held.EntityId, refreshCt)
                        .ConfigureAwait(false));
            });
    }
}
