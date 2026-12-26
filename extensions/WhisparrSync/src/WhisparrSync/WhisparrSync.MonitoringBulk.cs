using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Sdk;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Setup;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private void MapMonitoringBulkEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/entities/bulk-monitor",
            (MonitorBulkRequest request, ICurrentPrincipalAccessor principal, BackgroundWork work)
                => BulkMonitorEnqueue(request, principal, work))
            .WithName("WhisparrSyncBulkMonitor")
            .RequireCovePermission(PermissionMode.Any, RoutePermissions.Configure)
            .RequiresSetup();
    }

    private Results<Accepted<JobEnqueued>, BadRequestProblem, ForbiddenProblem> BulkMonitorEnqueue(
        MonitorBulkRequest request,
        ICurrentPrincipalAccessor principal,
        BackgroundWork work)
    {
        var (jobs, scopes, _) = work;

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

        if (SelectionRefusal(entityIds.Length, MaxEntityIdsPerRequest, "TOO_MANY_IDS", "entities")
            is { } refused)
        {
            return refused;
        }

        var batch = new MonitorBulkBatch(kind, verb, request.Scope, entityIds);

        var caller = EntityAuthorization.Snapshot(principal.Current);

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
            ? Selected(entityIds.Length, "studio", "studios")
            : Selected(entityIds.Length, "performer", "performers");

        // Exclusive so two batches over overlapping selections do not issue overlapping adds.
        var jobId = jobs.Enqueue(
            Identity.JobTypePrefix + MonitoringBulkJob.JobId,
            $"[{Name}] {rowLabel}, {selected}",
            (progress, ct) => RunBulkMonitorAsync(batch, caller, scopes, progress, ct),
            exclusive: true);

        return TypedResults.Accepted((string?)null, new JobEnqueued(jobId));
    }

    // Matched against the same constants the registration declares, so the spelling the selection
    // bar sends and the one the route accepts cannot drift apart.
    private static bool TryParseSelectionType(string? entityType, out WhisparrEntityKind kind)
    {
        switch (entityType)
        {
            case StudiosSelectionType:
                kind = WhisparrEntityKind.Studio;
                return true;
            case PerformersSelectionType:
                kind = WhisparrEntityKind.Performer;
                return true;
            default:
                kind = default;
                return false;
        }
    }
}
