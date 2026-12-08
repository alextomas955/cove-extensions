using Cove.Core.Auth;
using Cove.Core.Entities;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Library;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapSceneBatchEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(SceneBatchRoute,
            (SceneBatchRequest request, ICurrentPrincipalAccessor principal, BackgroundWork work)
                => EnqueueSceneBatch(request, principal, work))
            .WithName("WhisparrSyncSceneBatch")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);
    }

    // Exclusive, so two runs over overlapping selections cannot issue overlapping adds.
    internal Results<Accepted<JobEnqueued>, BadRequestProblem, ForbiddenProblem> EnqueueSceneBatch(
        SceneBatchRequest request,
        ICurrentPrincipalAccessor principal,
        BackgroundWork work)
    {
        var (jobs, scopes) = work;

        if (!HasConfigurePermission(principal))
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

        var parameters = SceneBatchJob.Encode(verb, coveIds);
        var caller = EntityAuthorization.Snapshot(principal.Current);

        var jobId = jobs.Enqueue(
            OwnJobTypePrefix + SceneBatchJob.JobId,
            $"[{Name}] Scenes, {coveIds.Length} selected",
            (progress, ct) => RunSceneBatchAsync(parameters, caller, scopes, progress, ct),
            exclusive: true);

        return TypedResults.Accepted((string?)null, new JobEnqueued(jobId));
    }

    // A search becomes one search per scene against every indexer the instance has, so its cost
    // multiplies outside Cove and it takes the lower bound.
    private static int BoundFor(SceneBatchVerb verb)
        => verb == SceneBatchVerb.Search ? MaxSceneSearchIdsPerRequest : MaxEntityIdsPerRequest;

    // The parameters are decoded tolerantly, so a run nobody can read does nothing rather than
    // faulting inside the host's job runner. Cancellation is rethrown after the summary is written,
    // so the host classifies the run as cancelled while the reader is still told what it managed to
    // do.
    private async Task RunSceneBatchAsync(
        IReadOnlyDictionary<string, string> parameters,
        CovePrincipal? caller,
        IServiceScopeFactory scopes,
        CoreJobProgress progress,
        CancellationToken ct)
    {
        var batch = SceneBatchJob.Decode(parameters);

        var target = new BatchTarget();

        // Read on the first scene an add, a monitor or a search reaches, and kept for the rest.
        SceneExclusionReading? exclusions = null;

        var run = batch.Verb is { } verb
            ? await SceneBatchJob.RunAsync(
                    batch.CoveIds, scopes, ReachAsync, ActOnOneAsync, progress, ct)
                .ConfigureAwait(false)
            : SceneBatchJob.Untaken;

        // The host's progress carries no summary field, so the run's one line rides the final
        // report's sub-task.
        progress.Report(1d, SceneBatchJob.SummaryOf(run));
        ct.ThrowIfCancellationRequested();

        Task<IReadOnlyList<int>> ReachAsync(
            IServiceProvider services, IReadOnlyList<int> coveIds, CancellationToken reachCt)
            => EntityAuthorization.AllowedOnlyAsync(
                services.GetRequiredService<IAuthorizationService>(),
                caller,
                EntityKinds.Video,
                Permissions.VideosRead,
                coveIds,
                reachCt);

        async Task<SceneRefusalKind> ActOnOneAsync(
            IServiceProvider services, int coveId, CancellationToken sceneCt)
        {
            if (await target.OfAsync(services, sceneCt).ConfigureAwait(false) is not { } resolved)
            {
                return SceneRefusalKind.NoInstanceConnected;
            }

            var whisparr = services.GetRequiredService<WhisparrAccess>();
            var sceneCards = services.GetRequiredService<ILibraryCardIdentityPort>();

            if (verb is SceneBatchVerb.Add or SceneBatchVerb.Monitor or SceneBatchVerb.Search)
            {
                exclusions ??= await ReadSelectionExclusionsAsync(
                    batch.CoveIds, resolved, sceneCards, whisparr.Log, sceneCt)
                    .ConfigureAwait(false);
            }

            // The same verbs the single-scene routes reach, so a selection cannot behave
            // differently from a click. A refusal is answered per scene and the run carries on.
            var acted = verb switch
            {
                SceneBatchVerb.Add => await AddSceneResolvedAsync(
                    coveId, resolved, exclusions, whisparr, sceneCards, scopes, sceneCt)
                    .ConfigureAwait(false),
                SceneBatchVerb.Monitor => await SetSceneMonitoringResolvedAsync(
                    monitored: true,
                    coveId,
                    resolved,
                    exclusions,
                    whisparr,
                    sceneCards,
                    sceneCt).ConfigureAwait(false),
                SceneBatchVerb.Unmonitor => await SetSceneMonitoringResolvedAsync(
                    monitored: false,
                    coveId,
                    resolved,
                    selection: null,
                    whisparr,
                    sceneCards,
                    sceneCt).ConfigureAwait(false),
                SceneBatchVerb.Search => await SearchSceneResolvedAsync(
                    coveId, resolved, exclusions, whisparr, sceneCards, sceneCt)
                    .ConfigureAwait(false),
                SceneBatchVerb.Exclude => await ExcludeSceneResolvedAsync(
                    coveId, resolved, whisparr, sceneCards, sceneCt)
                    .ConfigureAwait(false),
                _ => throw new InvalidOperationException(
                    $"{verb} is not a verb the scene selection carries."),
            };

            return acted.Refusal;
        }
    }
}
