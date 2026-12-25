using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapSceneLinkEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(SceneLinkFileRoute,
            (int coveId, ICurrentPrincipalAccessor principal, WhisparrAccess whisparr,
             ILibraryCardIdentityPort sceneCards, BackgroundWork work, CancellationToken ct)
                => LinkSceneFileAsync(
                    coveId, principal, whisparr, sceneCards, work, ct))
            .WithName("WhisparrSyncLinkSceneFile")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();
    }

    // The identifier is resolved here, in the caller's own scope, so a scene the caller cannot see
    // starts no run. The run itself acts as System.
    internal async Task<Results<Ok<SceneLinkEnqueued>, Accepted<SceneLinkEnqueued>, BadRequest, ForbiddenProblem>>
        LinkSceneFileAsync(
            int coveId,
            ICurrentPrincipalAccessor principal,
            WhisparrAccess whisparr,
            ILibraryCardIdentityPort sceneCards,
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

        if (await ResolveTargetAsync(whisparr, ct).ConfigureAwait(false)
            is not { } target)
        {
            return TypedResults.Ok(Refusing(SceneRefusalKind.NoInstanceConnected));
        }

        if (target.Source is not { } source)
        {
            return TypedResults.Ok(Refusing(SceneRefusalKind.DidNotReachWhisparr));
        }

        var identity = await sceneCards.ResolveOneAsync(coveId, source, ct).ConfigureAwait(false);
        if (identity.RemoteId is not { } remoteId)
        {
            return TypedResults.Ok(Refusing(identity.Refusal));
        }

        return TypedResults.Accepted(
            (string?)null,
            new SceneLinkEnqueued(
                await EnqueueSceneLinkAsync(work, sceneCards, coveId, remoteId, ct)
                    .ConfigureAwait(false),
                SceneRefusalKind.None));

        static SceneLinkEnqueued Refusing(SceneRefusalKind refusal) => new(null, refusal);
    }

    // Exclusive for the reason an entity's run is: the scene's folder can also be built by a run
    // for its studio or one of its performers.
    private async Task<string> EnqueueSceneLinkAsync(
        BackgroundWork work, ILibraryCardIdentityPort sceneCards, int coveId, string remoteId,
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
            (progress, ct) => RunSceneLinksAsync([new SceneToLink(coveId, remoteId)], scopes, (_, _) => { }, progress, ct),
            exclusive: true);
    }
}
