using Cove.Core.Auth;
using Cove.Core.Interfaces;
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
using WhisparrSync.Options;
using WhisparrSync.Setup;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    private readonly Lock _syncRunGate = new();

    private void MapSyncLibraryEndpoints(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(SyncPreviewRoute,
            (ICurrentPrincipalAccessor principal, BackgroundWork work,
             CredentialPort credentials,
             CancellationToken ct)
                => EnqueueSyncPreviewAsync(
                    principal, work, credentials, ct))
            .WithName("WhisparrSyncStartSyncPreview")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);

        endpoints.MapGet(SyncPreviewRoute,
            (ICurrentPrincipalAccessor principal, IJobService jobs, SyncPreviewCache counts,
             OptionsStore options, CredentialPort credentials,
             CancellationToken ct)
                => ReadSyncPreviewAsync(
                    principal, jobs, counts, options, credentials, ct))
            .WithName("WhisparrSyncGetSyncPreview")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions);

        endpoints.MapPost(SyncRunRoute,
            (SyncRunRequest? request, ICurrentPrincipalAccessor principal, BackgroundWork work,
             SyncPreviewCache counts)
                => EnqueueSyncRun(request, principal, work, counts))
            .WithName("WhisparrSyncStartSyncRun")
            .WithTags(WireTag)
            .RequireCovePermission(PermissionMode.Any, ConfigurePermissions)
            .RequiresSetup();
    }

    // Enqueued non-exclusive. The count creates nothing and changes nothing, and it must not queue
    // behind an unrelated run this extension made exclusive. It is refused while a library run is
    // in flight: the run counts again when it ends, and a count taken part way describes a library
    // the run is still changing. The refusal carries no job id, because the running job is not a
    // count the page could wait on.
    private async Task<Results<Ok<SyncEnqueued>, ForbiddenProblem>> EnqueueSyncPreviewAsync(
        ICurrentPrincipalAccessor principal,
        BackgroundWork work,
        CredentialPort credentials,
        CancellationToken ct)
    {
        var (jobs, scopes, _) = work;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        if (SyncRunInFlight(jobs) is not null)
        {
            return TypedResults.Ok(new SyncEnqueued(null, SyncRefusalKind.AlreadyRunning));
        }

        var refused = await SyncRefusalFor(credentials, ct).ConfigureAwait(false);
        if (refused is not SyncRefusalKind.None)
        {
            return TypedResults.Ok(new SyncEnqueued(null, refused));
        }

        var started = jobs.Enqueue(
            OwnJobTypePrefix + SyncPreviewJob.JobId,
            $"[{Name}] Count what would sync",
            (progress, runCt) => RunSyncPreviewAsync(scopes, progress, runCt),
            exclusive: false);

        return TypedResults.Ok(new SyncEnqueued(started, SyncRefusalKind.None));
    }

    // Whether a run is in flight is derived from the host's own job list rather than from a stored
    // flag, so it answers false the moment the run ends.
    private async Task<Results<Ok<SyncPreviewRead>, ForbiddenProblem>> ReadSyncPreviewAsync(
        ICurrentPrincipalAccessor principal,
        IJobService jobs,
        SyncPreviewCache counts,
        OptionsStore options,
        CredentialPort credentials,
        CancellationToken ct)
    {
        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        var running = SyncRunInFlight(jobs) is not null;
        if (await credentials.BindingAsync(ct).ConfigureAwait(false)
            is not { } binding)
        {
            return TypedResults.Ok(
                new SyncPreviewRead(
                    null, SyncRefusalKind.NoInstanceConnected, running, null, false));
        }

        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        return TypedResults.Ok(
            new SyncPreviewRead(
                counts.Held(binding.Instance),
                SyncRefusalKind.None,
                running,
                stored.Connection?.LastLibrarySyncAtUtc,
                counts.RecountFailed(binding.Instance)));
    }

    // Non-exclusive: a run lasts as long as the library is large and would hold the reader's own
    // scans and refreshes behind it. A second is refused while the first is pending or running,
    // read from the host's job list, which answers false the moment a run ends and empties on a
    // restart. The held counts are forgotten here rather than when the run starts, so the read
    // the page sends straight after the enqueue cannot answer the counts the run is about to change.
    //
    // The check and the enqueue are one step under the gate: two presses at once would each find no
    // run and start one.
    private Results<Ok<SyncEnqueued>, ForbiddenProblem> EnqueueSyncRun(
        SyncRunRequest? request,
        ICurrentPrincipalAccessor principal,
        BackgroundWork work,
        SyncPreviewCache counts)
    {
        var (jobs, scopes, _) = work;

        if (!HasConfigurePermission(principal))
        {
            return new ForbiddenProblem();
        }

        var alsoMonitor = request?.AlsoMonitor ?? false;

        lock (_syncRunGate)
        {
            if (SyncRunInFlight(jobs) is { } running)
            {
                return TypedResults.Ok(new SyncEnqueued(running.Id, SyncRefusalKind.AlreadyRunning));
            }

            var started = jobs.Enqueue(
                OwnJobTypePrefix + SyncLibraryJob.JobId,
                $"[{Name}] Sync library to Whisparr",
                (progress, runCt) => RunSyncLibraryAsync(alsoMonitor, scopes, progress, runCt),
                exclusive: false);
            counts.Forget();

            return TypedResults.Ok(new SyncEnqueued(started, SyncRefusalKind.None));
        }
    }

    private JobInfo? SyncRunInFlight(IJobService jobs)
        => jobs.GetAllJobs().FirstOrDefault(job =>
            string.Equals(
                job.Type, OwnJobTypePrefix + SyncLibraryJob.JobId, StringComparison.Ordinal)
            && job.Status is JobStatus.Pending or JobStatus.Running);

    private static async Task<SyncRefusalKind> SyncRefusalFor(
        CredentialPort credentials,
        CancellationToken ct)
        => await credentials.BindingAsync(ct).ConfigureAwait(false) is null
            ? SyncRefusalKind.NoInstanceConnected
            : SyncRefusalKind.None;
}
