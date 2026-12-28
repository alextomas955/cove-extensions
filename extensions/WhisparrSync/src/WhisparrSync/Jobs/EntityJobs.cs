using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Jobs;

internal sealed class EntityJobs(JobQueue jobs, EntityNamePort names)
{
    // Exclusive, because a video has a studio and performers at once: two jobs that overlapped
    // would act on the same scene twice.
    internal async Task<string> EnqueueAsync<TJob>(
        MonitoredEntity entity,
        string jobId,
        string doing,
        Func<TJob, IJobProgress, CancellationToken, Task> run,
        CancellationToken ct)
        where TJob : notnull
        => jobs.Enqueue(jobId, $"{doing}, {await NameOfAsync(entity, ct).ConfigureAwait(false)}", run, exclusive: true);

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
