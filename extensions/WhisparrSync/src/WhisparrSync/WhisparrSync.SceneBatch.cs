using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Scene;
using WhisparrSync.Setup;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapSceneBatchEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/scenes/batch",
            (SceneBatchRequest request, ICurrentPrincipalAccessor principal, BackgroundWork work)
                => EnqueueSceneBatch(request, principal, work))
            .WithName("WhisparrSyncSceneBatch")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    // Exclusive, so two runs over overlapping selections cannot issue overlapping adds.
    private Results<Accepted<JobEnqueued>, BadRequestProblem, ForbiddenProblem> EnqueueSceneBatch(
        SceneBatchRequest request,
        ICurrentPrincipalAccessor principal,
        BackgroundWork work)
    {
        var (jobs, scopes, _) = work;

        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        if (request.EntityType != VideosSelectionType)
        {
            return new BadRequestProblem(
                "UNSUPPORTED_ENTITY_TYPE", "This action runs on videos only.");
        }

        if (request.Verb is not { } verb)
        {
            return new BadRequestProblem("MISSING_VERB", "The request named no action to take.");
        }

        if (request.CoveIds is not { } coveIds)
        {
            return new BadRequestProblem("MISSING_ENTITY_IDS", "The request named no videos.");
        }

        if (SelectionRefusal(
                coveIds.Length,
                BoundFor(verb),
                verb == SceneBatchVerb.Search ? "TOO_MANY_SEARCH_IDS" : "TOO_MANY_IDS",
                "videos") is { } refused)
        {
            return refused;
        }

        var caller = EntityAuthorization.Snapshot(principal.Current);

        // Named as the selection bar names the row, so the job list tells the runs apart.
        var verbLabel = verb switch
        {
            SceneBatchVerb.Add => "Add",
            SceneBatchVerb.Monitor => "Monitor",
            SceneBatchVerb.Unmonitor => "Unmonitor",
            SceneBatchVerb.Search => "Search",
            SceneBatchVerb.Exclude => "Exclude",
            SceneBatchVerb.RemoveExclusion => "Remove exclusion",
            _ => throw new ArgumentOutOfRangeException(
                nameof(request), verb, "This verb has no label written down for it."),
        };

        var jobId = jobs.Enqueue(
            Identity.JobTypePrefix + SceneBatchJob.JobId,
            $"[{Name}] {verbLabel}, {Selected(coveIds.Length, "scene", "scenes")}",
            (progress, ct) => RunSceneBatchAsync(verb, coveIds, caller, scopes, progress, ct),
            exclusive: true);

        return TypedResults.Accepted((string?)null, new JobEnqueued(jobId));
    }

    // A search becomes one search per scene against every indexer the instance has, so its cost
    // multiplies outside Cove and it takes the lower bound.
    private static int BoundFor(SceneBatchVerb verb)
        => verb == SceneBatchVerb.Search ? MaxSceneSearchIdsPerRequest : MaxEntityIdsPerRequest;
}
