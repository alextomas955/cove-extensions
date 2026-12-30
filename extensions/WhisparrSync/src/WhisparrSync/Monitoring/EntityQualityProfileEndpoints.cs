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
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();

    // The profile is read back, because Whisparr's answer does not show that it took the change. A
    // later save in Whisparr can still undo it, as it can a search name.
    //
    // The change does not get the caller's token, for the same reason as that of a search name.
    private static async Task<Results<Ok<QualityProfileChangeResult>, BadRequest>> ChangeAsync(
        [AsParameters] EntityRoute route,
        QualityProfileChangeRequest request,
        WhisparrTargets targets,
        HeldEntityReader entities,
        StudioChanges changes,
        CancellationToken ct)
    {
        if (!RouteInput.TryReadEntity(route, out var kind) || request.QualityProfileId < 1)
        {
            return TypedResults.BadRequest();
        }

        return TypedResults.Ok(new QualityProfileChangeResult(
            await targets.ResolveAsync(ct).ConfigureAwait(false) is { } target
                ? await changes.RunAsync(kind, token => SetAsync(target, token), CancellationToken.None)
                    .ConfigureAwait(false)
                : RefusalKind.NotConfigured));

        async Task<Refusal> SetAsync(WhisparrTarget target, CancellationToken changeCt)
        {
            var reading = await entities.ReadAsync(kind, route.CoveId, target, changeCt).ConfigureAwait(false);
            if (reading.Value is not { } held)
            {
                return reading.Refusal;
            }

            if (await QualityProfileOffered.RefusalOfAsync(request.QualityProfileId, target, changeCt)
                    .ConfigureAwait(false) is var notOffered and not RefusalKind.None)
            {
                return notOffered;
            }

            var sent = target.Counted(await target.Instance
                .SetEntityQualityProfileAsync(kind, held.EntityId, request.QualityProfileId, changeCt)
                .ConfigureAwait(false));
            if (!sent.Taken)
            {
                return Refusal.OfWrite(sent);
            }

            var after = await entities.ReadAsync(kind, route.CoveId, target, changeCt).ConfigureAwait(false);
            return after.Value?.State.QualityProfileId == request.QualityProfileId
                ? RefusalKind.None
                : RefusalKind.InstanceDidNotReportTheChange;
        }
    }
}
