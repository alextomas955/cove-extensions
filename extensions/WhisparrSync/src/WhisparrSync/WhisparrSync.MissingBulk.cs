using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Missing;
using WhisparrSync.Setup;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapMissingBulkEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(MissingBulkMonitorRoute,
            ([AsParameters] EntityRoute route, MissingBulkRequest request,
             ICurrentPrincipalAccessor principal, [FromServices] IAuthorizationService authz,
             BackgroundWork work, WhisparrAccess whisparr, CancellationToken ct)
                => EnqueueMissingBulkMonitorAsync(
                    route, request, principal, authz, work, whisparr, ct))
            .WithName("WhisparrSyncMonitorMissingSelection")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();
    }

    // Answers the run id immediately. A selection is a page of scenes and each one is a request to a
    // third party, so waiting for the run would hold the browser open for its whole length.
    private async Task<Results<Ok<MissingBulkEnqueued>, BadRequest, ForbiddenProblem>>
        EnqueueMissingBulkMonitorAsync(
            EntityRoute route,
            MissingBulkRequest request,
            ICurrentPrincipalAccessor principal,
            IAuthorizationService authz,
            BackgroundWork work,
            WhisparrAccess whisparr,
            CancellationToken ct)
    {
        var (_, coveId) = route;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        // Bounded to one page of scenes: a longer body is one no page of this surface can produce,
        // and the run's cost grows with what it carries.
        if (!TryReadEntity(route, out var entityKind)
            || !Enum.IsDefined(request.Verb)
            || request is not { ProviderSceneIds.Count: > 0 }
            || request.ProviderSceneIds.Count > MaxMissingPerPage
            || !request.ProviderSceneIds.All(IsBoundedSceneId))
        {
            return TypedResults.BadRequest();
        }

        if (!await CallerMayReadAsync(authz, principal, entityKind, coveId, ct).ConfigureAwait(false))
        {
            return new ForbiddenProblem();
        }

        if (await OutboundPair.BindingAsync(whisparr.Credentials, ct).ConfigureAwait(false) is null)
        {
            return TypedResults.Ok(
                new MissingBulkEnqueued(null, MissingRefusalKind.NoInstanceConnected));
        }

        return TypedResults.Ok(
            new MissingBulkEnqueued(
                await EnqueueMissingBulkAsync(
                    work,
                    new MissingBulkBatch(entityKind, coveId, request.ProviderSceneIds, request.Verb),
                    ct).ConfigureAwait(false),
                MissingRefusalKind.None));
    }

    // One job for the whole selection: a job per scene would put a page of rows in the host's job
    // list for one gesture. Exclusive because one scene can be reached from two entities, a video
    // carrying a studio and its performers at once, so overlapping runs would offer it twice.
    private async Task<string> EnqueueMissingBulkAsync(
        BackgroundWork work, MissingBulkBatch batch, CancellationToken ct)
    {
        var (jobs, scopes, names) = work;
        var entity = await OneEntityAsync(names, batch.Kind, batch.CoveId, ct).ConfigureAwait(false);
        var scenes = Selected(batch.ProviderSceneIds.Count, "scene", "scenes");

        return jobs.Enqueue(
            OwnJobTypePrefix + MissingBulkJob.JobId,
            $"[{Name}] {VerbLabelOf(batch.Verb)} {scenes}, {entity}",
            (progress, ct) => RunMissingBulkAsync(batch, scopes, progress, ct),
            exclusive: true);
    }

    // Every verb but these two runs as an unmonitor, so it is labelled as one.
    private static string VerbLabelOf(MissingBulkVerb verb)
        => verb switch
        {
            MissingBulkVerb.Monitor => "Monitor",
            MissingBulkVerb.Search => "Search",
            _ => "Unmonitor",
        };
}
