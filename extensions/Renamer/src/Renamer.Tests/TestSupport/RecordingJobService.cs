using Cove.Core.Interfaces;

namespace Renamer.Tests.TestSupport;

// Records each enqueue and never runs the work. The delegate is kept, so a test can run it.
public sealed class RecordingJobService(JobInfo? job = null, JobOwner? jobOwner = null, params JobInfo[] running) : IJobService
{
    public List<(string type, string description, bool exclusive)> Enqueued { get; } = [];

    public List<string> Cancelled { get; } = [];

    public List<Func<IJobProgress, CancellationToken, Task>> Work { get; } = [];

    public string Enqueue(string type, string description, Func<IJobProgress, CancellationToken, Task> work, bool exclusive = true)
    {
        Enqueued.Add((type, description, exclusive));
        Work.Add(work);
        return "job-123";
    }

    public Task RunTheOnlyJobAsync() => Assert.Single(Work)(new NullProgress(), CancellationToken.None);

    public JobInfo? GetJob(string jobId) => job is not null && job.Id == jobId ? job : null;

    // As in Cove: without includeAll only the owner gets the job, and nobody gets a job with no owner.
    public JobInfo? GetJobFor(JobOwner? owner, string jobId, bool includeAll)
    {
        if (!includeAll && (jobOwner is null || jobOwner != owner))
        {
            return null;
        }

        return GetJob(jobId);
    }

    public bool Cancel(string jobId)
    {
        Cancelled.Add(jobId);
        return true;
    }

    public bool ReorderQueued(string jobId, string? beforeJobId) => throw new NotSupportedException();
    public IReadOnlyList<JobInfo> GetAllJobs() => running;
    public IReadOnlyList<JobInfo> GetJobHistory() => throw new NotSupportedException();

    private sealed class NullProgress : IJobProgress
    {
        public void Report(double progress, string? subTask = null)
        {
        }
    }
}
