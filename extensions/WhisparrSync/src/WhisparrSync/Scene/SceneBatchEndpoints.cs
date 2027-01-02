using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Setup;

namespace WhisparrSync.Scene;

internal static class SceneBatchEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/scenes/batch", EnqueueSceneBatch)
            .WithName("WhisparrSyncSceneBatch")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();
    }

    // Exclusive, so two runs over overlapping selections cannot send overlapping adds.
    private static Results<Accepted<JobEnqueued>, BadRequestProblem> EnqueueSceneBatch(
        SceneBatchRequest request,
        ICurrentPrincipalAccessor principal,
        JobQueue jobs)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.EntityType != SelectionInput.VideosType)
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

        if (SelectionInput.RefusalOf(
                coveIds.Length,
                BoundFor(verb),
                verb.IsSearch() ? "TOO_MANY_SEARCH_IDS" : "TOO_MANY_IDS",
                "videos") is { } refused)
        {
            return refused;
        }

        var batch = new SceneBatch(verb, coveIds)
        {
            Caller = EntityAuthorization.Snapshot(principal.Current),
        };

        // Named as the selection bar names the row, so the job list tells the runs apart.
        var verbLabel = verb switch
        {
            SceneBatchVerb.Sync => "Sync my scenes",
            SceneBatchVerb.Monitor => "Monitor",
            SceneBatchVerb.Unmonitor => "Unmonitor",
            SceneBatchVerb.Search => "Search",
            SceneBatchVerb.SearchBetterFiles => "Search for better files",
            SceneBatchVerb.Exclude => "Exclude",
            SceneBatchVerb.RemoveExclusion => "Remove exclusion",
            _ => throw new ArgumentOutOfRangeException(
                nameof(request), verb, "This verb has no label written down for it."),
        };

        var jobId = jobs.Enqueue<SceneBatchJob>(
            SceneBatchJob.JobId,
            $"{verbLabel}: {JobQueue.Selected(coveIds.Length, "scene", "scenes")}",
            (job, progress, ct) => job.RunAsync(batch, progress, ct),
            exclusive: true);

        return TypedResults.Accepted((string?)null, new JobEnqueued(jobId));
    }

    // A search becomes one search per scene against every indexer Whisparr has, so its cost
    // multiplies outside Cove and it takes the lower bound.
    private static int BoundFor(SceneBatchVerb verb)
        => verb.IsSearch() ? SelectionInput.MaxSceneSearchIdsPerRequest : SelectionInput.MaxEntityIdsPerRequest;
}
