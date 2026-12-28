using Cove.Core.Auth;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Adding;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Setup;

namespace WhisparrSync.Monitoring;

internal static class EntityQualityProfileEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
        => endpoints.MapPost("/entity/{kind}/{coveId}/quality-profile", ChangeAsync)
            .WithName("WhisparrSyncSetEntityQualityProfile")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();

    // The profile is read back, because Whisparr's answer does not show that it took the change. A
    // scene list read under way in Whisparr can still save its older copy of the entity afterwards.
    // No read here would see that, because nothing says when that copy is saved.
    private static async Task<Results<Ok<QualityProfileChangeResult>, BadRequest>> ChangeAsync(
        [AsParameters] EntityRoute route,
        QualityProfileChangeRequest request,
        WhisparrTargets targets,
        HeldEntityReader entities,
        CancellationToken ct)
    {
        if (!RouteInput.TryReadEntity(route, out var kind) || request.QualityProfileId < 1)
        {
            return TypedResults.BadRequest();
        }

        return TypedResults.Ok(new QualityProfileChangeResult(
            await targets.ResolveAsync(ct).ConfigureAwait(false) is { } target
                ? await SetAsync(target).ConfigureAwait(false)
                : RefusalKind.NotConfigured));

        async Task<Refusal> SetAsync(WhisparrTarget target)
        {
            var reading = await entities.ReadAsync(kind, route.CoveId, target, ct).ConfigureAwait(false);
            if (reading.Value is not { } held)
            {
                return reading.Refusal;
            }

            if (await QualityProfileOffered.RefusalOfAsync(request.QualityProfileId, target, ct)
                    .ConfigureAwait(false) is var notOffered and not RefusalKind.None)
            {
                return notOffered;
            }

            var sent = target.Counted(await target.Instance
                .SetEntityQualityProfileAsync(kind, held.EntityId, request.QualityProfileId, ct)
                .ConfigureAwait(false));
            if (!sent.Taken)
            {
                return Refusal.OfWrite(sent);
            }

            var after = await entities.ReadAsync(kind, route.CoveId, target, ct).ConfigureAwait(false);
            return after.Value?.State.QualityProfileId == request.QualityProfileId
                ? RefusalKind.None
                : RefusalKind.InstanceDidNotReportTheChange;
        }
    }
}
