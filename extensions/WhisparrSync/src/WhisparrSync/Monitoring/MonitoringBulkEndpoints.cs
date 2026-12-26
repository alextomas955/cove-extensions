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

/// <summary>The route that runs one action on a selection of studios or performers.</summary>
internal static class MonitoringBulkEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entities/bulk-monitor",
            (MonitorBulkRequest request, ICurrentPrincipalAccessor principal, JobQueue jobs)
                => BulkMonitorEnqueue(request, principal, jobs))
            .WithName("WhisparrSyncBulkMonitor")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    private static Results<Accepted<JobEnqueued>, BadRequestProblem, ForbiddenProblem> BulkMonitorEnqueue(
        MonitorBulkRequest request,
        ICurrentPrincipalAccessor principal,
        JobQueue jobs)
    {
        if (!RoutePermissions.MayConfigure(principal))
        {
            return new ForbiddenProblem();
        }

        ArgumentNullException.ThrowIfNull(request);

        if (!TryParseSelectionType(request.EntityType, out var kind))
        {
            return new BadRequestProblem(
                "UNSUPPORTED_ENTITY_TYPE", "This extension does not monitor that kind of entity.");
        }

        // Checked before the id guards: a caller told to split an over-cap selection would resend
        // two halves that still name no verb.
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

        // Named as the selection bar names the row, so the job list tells the runs apart. A studio's
        // monitor rows are its two scopes, and a performer's one monitor row carries no scope.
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

        // Exclusive so two batches over overlapping selections do not issue overlapping adds.
        var jobId = jobs.Enqueue<MonitorSelectionJob>(
            MonitoringBulkJob.JobId,
            $"{rowLabel}, {selected}",
            (job, progress, ct) => job.RunAsync(batch, progress, ct),
            exclusive: true);

        return TypedResults.Accepted((string?)null, new JobEnqueued(jobId));
    }

    // Matched against the same constants the registration declares, so the spelling the selection
    // bar sends and the one the route accepts cannot drift apart.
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
