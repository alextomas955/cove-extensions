using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Monitoring;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Jobs;

/// <summary>Enqueues a job over one studio or performer, which Cove's job list names it after.</summary>
/// <remarks>The name is read in the request's own scope, before the job is enqueued.</remarks>
internal sealed class EntityJobs(JobQueue jobs, EntityNamePort names)
{
    // Exclusive, because two entities can name one scene: a video carries a studio and its performers
    // at once, so jobs that overlapped would act on the same scene twice.
    internal async Task<string> EnqueueAsync<TJob>(
        MonitoredEntity entity,
        string jobId,
        string doing,
        Func<TJob, IJobProgress, CancellationToken, Task> run,
        CancellationToken ct)
        where TJob : notnull
        => jobs.Enqueue(jobId, $"{doing}, {await NameOfAsync(entity, ct).ConfigureAwait(false)}", run, exclusive: true);

    // Its kind where the library holds no such entity.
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
