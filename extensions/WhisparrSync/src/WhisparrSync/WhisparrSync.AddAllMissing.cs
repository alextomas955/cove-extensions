using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Refusals;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapAddAllMissingEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(AddAllMissingRoute,
            ([AsParameters] EntityRoute route, ICurrentPrincipalAccessor principal, WhisparrTargets targets, EntityIdentityPort identities,
             BackgroundWork work, CancellationToken ct)
                => AddAllMissingEntityAsync(
                    route, principal, targets, identities, work, ct))
            .WithName("WhisparrSyncAddAllMissing")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();
    }

    // Takes no body: the entity comes from the route and every outbound value is read from the
    // library's own rows or the instance's record of the entity. Enqueued rather than awaited, so no
    // caller holds a request thread for the length of an entity's catalogue.
    private async Task<Results<Ok<AddAllMissingEnqueued>, Accepted<AddAllMissingEnqueued>, BadRequest, ForbiddenProblem>>
        AddAllMissingEntityAsync(
            EntityRoute route,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            EntityIdentityPort identities,
            BackgroundWork work,
            CancellationToken ct)
    {
        var (_, scopes, _) = work;

        var (_, coveId) = route;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (!TryReadEntity(route, out var entityKind))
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
            identities,
            addCt => AddDefaultsResolver.ForEntityInRequestAsync(
                scopes, target, new MonitoredEntity(entityKind, coveId), addCt),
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
                await EnqueueAddAllMissingAsync(work, entityKind, coveId, ct).ConfigureAwait(false),
                MonitorRefusalKind.None));
    }

    // Reached from the route and again when the run starts, minutes apart. The values it reads are
    // the instance's own and may change in between, so both paths resolve through this one method.
    private static async Task<Resolved<AddAllMissingAiming>> ResolveAddAllMissingAsync(
        WhisparrEntityKind kind,
        int coveId,
        WhisparrTarget target,
        EntityIdentityPort identities,
        Func<CancellationToken, Task<Resolved<AddDefaults>>> readDefaults,
        CancellationToken ct)
    {
        if (target.Source is not { } source)
        {
            return target.SourceRefusal;
        }

        var reading = await ReadHeldEntityAsync(kind, coveId, target, identities, ct)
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

        return new AddAllMissingAiming(
            source,
            async (foreignId, registerCt) =>
            {
                target.Unanswered.ThrowIfStopped();
                return (await AddOwnedSceneAsync(target, foreignId, composeWith, folder: null, registerCt)
                    .ConfigureAwait(false)).Registration;
            },
            async refreshCt =>
            {
                target.Counted(
                    await target.Instance.RefreshCatalogueAsync(kind, held.EntityId, refreshCt)
                        .ConfigureAwait(false));
            });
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
