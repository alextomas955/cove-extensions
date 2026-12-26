using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapSceneLinkEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(SceneLinkFileRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             LibraryCardIdentityPort sceneCards, BackgroundWork work, CancellationToken ct)
                => LinkSceneFileAsync(
                    coveId, principal, targets, sceneCards, work, ct))
            .WithName("WhisparrSyncLinkSceneFile")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();
    }

    // The identifier is resolved here, in the caller's own scope, so a scene the caller cannot see
    // starts no run. The run itself acts as System.
    private async Task<Results<Ok<SceneLinkEnqueued>, Accepted<SceneLinkEnqueued>, BadRequest, ForbiddenProblem>>
        LinkSceneFileAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            LibraryCardIdentityPort sceneCards,
            BackgroundWork work,
            CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (coveId < 1)
        {
            return TypedResults.BadRequest();
        }

        var (resolved, refusal) = await ResolveSceneAsync(
            coveId, await targets.ResolveAsync(ct).ConfigureAwait(false), sceneCards, ct).ConfigureAwait(false);
        if (resolved is null)
        {
            return TypedResults.Ok(new SceneLinkEnqueued(null, refusal));
        }

        return TypedResults.Accepted(
            (string?)null,
            new SceneLinkEnqueued(
                await EnqueueSceneLinkAsync(work, sceneCards, coveId, resolved.RemoteId, ct)
                    .ConfigureAwait(false),
                SceneRefusalKind.None));
    }

    // Exclusive for the reason an entity's run is: the scene's folder can also be built by a run
    // for its studio or one of its performers.
    private async Task<string> EnqueueSceneLinkAsync(
        BackgroundWork work, LibraryCardIdentityPort sceneCards, int coveId, string remoteId,
        CancellationToken ct)
    {
        var (jobs, scopes, _) = work;
        var scene = await sceneCards.TitleOfAsync(coveId, ct).ConfigureAwait(false)
            is { Length: > 0 } title
            ? title
            : "one scene";

        return jobs.Enqueue(
            OwnJobTypePrefix + ReflectOwnedJob.JobId,
            $"[{Name}] Link my file, {scene}",
            (progress, ct) => RunSceneLinkAsync(new SceneToLink(coveId, remoteId), scopes, progress, ct),
            exclusive: true);
    }
}
