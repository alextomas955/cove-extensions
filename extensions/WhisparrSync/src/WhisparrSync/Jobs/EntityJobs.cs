using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Api;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Refusals;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Jobs;

/// <summary>Jobs on one studio or performer, for the account that starts them.</summary>
/// <remarks>
/// Such a job runs as System and can wait behind other jobs, so it checks as it starts whether the
/// account may still see the entity. It asks with the roles the account had when it started the job.
/// </remarks>
internal sealed class EntityJobs(
    JobQueue jobs,
    EntityNamePort names,
    ICurrentPrincipalAccessor principal,
    IAuthorizationService authorization,
    IServiceProvider services)
{
    // Set in the scope of a running job, where the current principal is System.
    private CovePrincipal? _startedBy;

    // Exclusive, because a video has a studio and performers at once: two jobs that overlapped
    // would act on the same scene twice.
    internal async Task<string> EnqueueAsync<TJob>(
        MonitoredEntity entity,
        string jobId,
        string doing,
        Func<TJob, IJobProgress, CancellationToken, Task> run,
        CancellationToken ct)
        where TJob : notnull
    {
        var caller = _startedBy ?? EntityAuthorization.Snapshot(principal.Current);
        return jobs.Enqueue<EntityJobs>(
            jobId,
            $"{doing}, {await NameOfAsync(entity, ct).ConfigureAwait(false)}",
            (job, progress, runCt) => job.RunAsync(entity, caller, run, progress, runCt),
            exclusive: true);
    }

    private async Task RunAsync<TJob>(
        MonitoredEntity entity,
        CovePrincipal? caller,
        Func<TJob, IJobProgress, CancellationToken, Task> run,
        IJobProgress progress,
        CancellationToken ct)
        where TJob : notnull
    {
        if (!await EntityReach.MayReadAsync(authorization, caller, entity.Kind, entity.CoveId, ct)
                .ConfigureAwait(false))
        {
            throw RunReport.NothingDone(
                RunRefusal.SentenceFor(RefusalKind.CallerMayNotReachThisEntity), progress);
        }

        _startedBy = caller;
        await run(services.GetRequiredService<TJob>(), progress, ct).ConfigureAwait(false);
    }

    private async Task<string> NameOfAsync(MonitoredEntity entity, CancellationToken ct)
    {
        if ((await names.ReadNameAsync(entity.Kind, entity.CoveId, ct).ConfigureAwait(false))?.Name
            is { Length: > 0 } name)
        {
            return name;
        }

        return entity.Kind switch
        {
            WhisparrEntityKind.Studio => "one studio",
            WhisparrEntityKind.Performer => "one performer",
            _ => throw new ArgumentOutOfRangeException(nameof(entity)),
        };
    }
}
