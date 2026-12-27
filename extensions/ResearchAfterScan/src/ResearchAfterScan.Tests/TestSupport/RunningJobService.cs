using System.Globalization;
using Cove.Core.Interfaces;

namespace ResearchAfterScan.Tests.TestSupport;

/// <summary>Runs jobs the way Cove does.</summary>
/// <remarks>
/// Exclusive jobs run one after the other. Any other job starts at once, on the thread that enqueues it.
/// </remarks>
internal sealed class RunningJobService : IJobService
{
    private readonly Lock _gate = new();
    private readonly List<Job> _jobs = [];
    private Task _exclusive = Task.CompletedTask;

    public string Enqueue(
        string type, string description, Func<IJobProgress, CancellationToken, Task> work, bool exclusive = true)
    {
        var job = new Job(_gate, exclusive, type, description);
        lock (_gate)
        {
            _jobs.Add(job);
            job.Info = job.Info with { Id = _jobs.Count.ToString(CultureInfo.InvariantCulture) };
            if (exclusive)
            {
                _exclusive = RunAfterAsync(_exclusive, job, work);
            }
        }

        if (!exclusive)
        {
            _ = RunAsync(job, work);
        }

        return job.Info.Id;
    }

    public bool Cancel(string jobId)
    {
        lock (_gate)
        {
            var job = _jobs.Single(job => job.Info.Id == jobId);
            switch (job.Info.Status)
            {
                case JobStatus.Pending:
                    job.Info = job.Info with { Status = JobStatus.Cancelled };
                    return true;
                case JobStatus.Running:
                    job.Stopping.Cancel();
                    return true;
                default:
                    return false;
            }
        }
    }

    public JobInfo? GetJob(string jobId)
    {
        lock (_gate)
        {
            return _jobs.SingleOrDefault(job => job.Info.Id == jobId)?.Info;
        }
    }

    public IReadOnlyList<Job> OfType(string type)
    {
        lock (_gate)
        {
            return [.. _jobs.Where(job => job.Info.Type == type)];
        }
    }

    public bool ReorderQueued(string jobId, string? beforeJobId) => false;

    public IReadOnlyList<JobInfo> GetAllJobs() => [];

    public IReadOnlyList<JobInfo> GetJobHistory() => [];

    private async Task RunAfterAsync(Task previous, Job job, Func<IJobProgress, CancellationToken, Task> work)
    {
        await previous;
        await Task.Yield();
        await RunAsync(job, work);
    }

    private async Task RunAsync(Job job, Func<IJobProgress, CancellationToken, Task> work)
    {
        lock (_gate)
        {
            if (job.Info.Status != JobStatus.Pending)
            {
                return;
            }

            job.Info = job.Info with { Status = JobStatus.Running };
        }

        var (status, error) = (JobStatus.Completed, (string?)null);
        try
        {
            await work(job, job.Stopping.Token);
        }
        catch (OperationCanceledException) when (job.Stopping.IsCancellationRequested)
        {
            status = JobStatus.Cancelled;
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            (status, error) = (JobStatus.Failed, failure.Message);
        }

        lock (_gate)
        {
            job.Info = job.Info with { Status = status, Error = error };
        }
    }

    internal sealed class Job(Lock gate, bool exclusive, string type, string description) : IJobProgress
    {
        private readonly List<string?> _reports = [];

        public JobInfo Info { get; set; } = new(
            "", type, description, JobStatus.Pending, 0, null, DateTime.UnixEpoch, null, null);

        public bool Exclusive => exclusive;

        public CancellationTokenSource Stopping { get; } = new();

        public bool HasReported(string text)
        {
            lock (gate)
            {
                return _reports.Contains(text);
            }
        }

        public void Report(double progress, string? subTask = null)
        {
            lock (gate)
            {
                Assert.InRange(progress, 0, 1);
                _reports.Add(subTask);
            }
        }

        public void SetSummary(string summary)
        {
            lock (gate)
            {
                Info = Info with { Summary = summary };
            }
        }

        public void Complete(JobUnitOutcome outcome)
        {
            lock (gate)
            {
                Info = Info with
                {
                    UnitsCompleted = (Info.UnitsCompleted ?? 0) + 1,
                    UnitsSucceeded = (Info.UnitsSucceeded ?? 0) + (outcome == JobUnitOutcome.Succeeded ? 1 : 0),
                    UnitsSkipped = (Info.UnitsSkipped ?? 0) + (outcome == JobUnitOutcome.Skipped ? 1 : 0),
                    UnitsFailed = (Info.UnitsFailed ?? 0) + (outcome == JobUnitOutcome.Failed ? 1 : 0),
                };
            }
        }
    }
}
