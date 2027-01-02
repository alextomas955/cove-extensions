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
        endpoints.MapPost("/entities/bulk-monitor", BulkMonitorEnqueue)
            .WithName("WhisparrSyncBulkMonitor")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Use)
            .RequiresSetup();
    }

    private static Results<Accepted<JobEnqueued>, BadRequestProblem> BulkMonitorEnqueue(
        MonitorBulkRequest request,
        ICurrentPrincipalAccessor principal,
        JobQueue jobs)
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
            (MonitorBulkVerb.SyncScenes, _) => "Sync my scenes",
            _ => throw new ArgumentOutOfRangeException(
                nameof(request), verb, "This verb has no label written down for it."),
        };

        var selected = kind == WhisparrEntityKind.Studio
            ? JobQueue.Selected(entityIds.Length, "studio", "studios")
            : JobQueue.Selected(entityIds.Length, "performer", "performers");

        // Exclusive, so two batches over overlapping selections do not send overlapping adds.
        var jobId = jobs.Enqueue<MonitoringBulkJob>(
            MonitoringBulkJob.JobId,
            $"{rowLabel}: {selected}",
            (job, progress, ct) => job.RunAsync(batch, progress, ct),
            exclusive: true);

        return TypedResults.Accepted((string?)null, new JobEnqueued(jobId));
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
