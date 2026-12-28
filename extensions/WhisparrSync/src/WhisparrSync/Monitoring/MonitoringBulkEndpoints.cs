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

namespace WhisparrSync.Monitoring;

internal static class MonitoringBulkEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entities/bulk-monitor", BulkMonitorEnqueueAsync)
            .WithName("WhisparrSyncBulkMonitor")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    private static async Task<Results<Accepted<JobEnqueued>, BadRequestProblem>> BulkMonitorEnqueueAsync(
        MonitorBulkRequest request,
        ICurrentPrincipalAccessor principal,
        JobQueue jobs,
        NewReleasesPresses newReleases)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!TryParseSelectionType(request.EntityType, out var kind))
        {
            return new BadRequestProblem(
                "UNSUPPORTED_ENTITY_TYPE", "This extension does not monitor that kind of entity.");
        }

        // Checked before the id guards: a caller told to split a selection that is too large would
        // resend two halves that still name no verb.
        if (request.Verb is not { } verb)
        {
            return new BadRequestProblem("MISSING_VERB", "The request named no action to take.");
        }

        if (request.EntityIds is not { } entityIds)
        {
            return new BadRequestProblem("MISSING_ENTITY_IDS", "The request named no entities.");
        }

        if (SelectionInput.RefusalOf(entityIds.Length, SelectionInput.MaxEntityIdsPerRequest, "TOO_MANY_IDS", "entities")
            is { } refused)
        {
            return refused;
        }

        var batch = new MonitorBulkBatch(kind, verb, request.Scope, entityIds)
        {
            Caller = EntityAuthorization.Snapshot(principal.Current),
        };

        // Named as the selection bar names the row, so the job list tells the runs apart.
        var rowLabel = (verb, request.Scope) switch
        {
            (MonitorBulkVerb.Monitor, MonitorScope.FutureScenes) => "Monitor new releases",
            (MonitorBulkVerb.Monitor, MonitorScope.AllScenes) => "Monitor all scenes",
            (MonitorBulkVerb.Monitor, _) => "Monitor",
            (MonitorBulkVerb.Unmonitor, _) => "Unmonitor",
            (MonitorBulkVerb.SearchAllMonitored, _) => "Search all monitored",
            _ => throw new ArgumentOutOfRangeException(
                nameof(request), verb, "This verb has no label written down for it."),
        };

        var selected = kind == WhisparrEntityKind.Studio
            ? JobQueue.Selected(entityIds.Length, "studio", "studios")
            : JobQueue.Selected(entityIds.Length, "performer", "performers");

        // Another verb over a selection needs no word to a job before it, because it runs after it.
        var jobId = verb is MonitorBulkVerb.Monitor
            && EntityMonitoring.ListsOlderScenesFirst(kind, batch.ScopeOrDefault)
                ? await newReleases
                    .OpenAsync(
                        entityIds,
                        press => Task.FromResult(Enqueue(batch with { NewReleases = press })),
                        started => started)
                    .ConfigureAwait(false)
                : Enqueue(batch);

        return TypedResults.Accepted((string?)null, new JobEnqueued(jobId));

        // Exclusive, so two batches over overlapping selections do not send overlapping adds.
        string Enqueue(MonitorBulkBatch enqueued)
            => jobs.Enqueue<MonitoringBulkJob>(
                MonitoringBulkJob.JobId,
                $"{rowLabel}, {selected}",
                (job, progress, ct) => job.RunAsync(enqueued, progress, ct),
                exclusive: true);
    }

    // Matched against the constants the registration declares, which are what the selection bar
    // sends.
    private static bool TryParseSelectionType(string? entityType, out WhisparrEntityKind kind)
    {
        switch (entityType)
        {
            case SelectionInput.StudiosType:
                kind = WhisparrEntityKind.Studio;
                return true;
            case SelectionInput.PerformersType:
                kind = WhisparrEntityKind.Performer;
                return true;
            default:
                kind = default;
                return false;
        }
    }
}
