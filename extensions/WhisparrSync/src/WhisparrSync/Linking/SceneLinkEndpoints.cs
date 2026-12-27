using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Scene;
using WhisparrSync.Setup;

namespace WhisparrSync.Linking;

/// <summary>The route that links the file of one scene.</summary>
internal static class SceneLinkEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/scene/{coveId}/link-file",
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrTargets targets,
             SceneReader scenes, LibraryCardIdentityPort sceneCards, JobQueue jobs, CancellationToken ct)
                => LinkSceneFileAsync(
                    coveId, principal, targets, scenes, sceneCards, jobs, ct))
            .WithName("WhisparrSyncLinkSceneFile")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // The identifier is resolved here, in the caller's own scope, so a scene the caller cannot see
    // starts no run. The run itself acts as System.
    private static async Task<Results<Ok<SceneLinkEnqueued>, Accepted<SceneLinkEnqueued>, BadRequest, ForbiddenProblem>>
        LinkSceneFileAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrTargets targets,
            SceneReader scenes,
            LibraryCardIdentityPort sceneCards,
            JobQueue jobs,
            CancellationToken ct)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        if (coveId < 1)
        {
            return TypedResults.BadRequest();
        }

        var (resolved, refusal) = await scenes.ResolveAsync(
            coveId, await targets.ResolveAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        if (resolved is null)
        {
            return TypedResults.Ok(new SceneLinkEnqueued(null, refusal));
        }

        return TypedResults.Accepted(
            (string?)null,
            new SceneLinkEnqueued(
                await EnqueueSceneLinkAsync(jobs, sceneCards, coveId, resolved.RemoteId, ct)
                    .ConfigureAwait(false),
                SceneRefusalKind.None));
    }

    // Exclusive for the reason an entity's run is: the scene's folder can also be built by a run
    // for its studio or one of its performers.
    private static async Task<string> EnqueueSceneLinkAsync(
        JobQueue jobs, LibraryCardIdentityPort sceneCards, int coveId, string remoteId,
        CancellationToken ct)
    {
        var scene = await sceneCards.TitleOfAsync(coveId, ct).ConfigureAwait(false)
            is { Length: > 0 } title
            ? title
            : "one scene";

        return jobs.Enqueue<LinkSceneFileJob>(
            LinkEntityFilesJob.JobId,
            $"Link my file, {scene}",
            (job, progress, runCt) => job.RunAsync(new SceneToLink(coveId, remoteId, FileId: null), progress, runCt),
            exclusive: true);
    }
}
