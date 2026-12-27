using System.Globalization;
using Cove.Core.Auth;
using Cove.Core.Interfaces;

namespace WhisparrSync.Tests.TestSupport;

public sealed record EnqueuedJob(
    string Type, string Description, bool Exclusive, Func<IJobProgress, CancellationToken, Task> Work);

// Keeps the work rather than starting it, so a case can assert a request was refused before
// anything was enqueued, and a case that wants the batch runs the delegate by hand. A job is pending
// until a case runs it.
internal sealed class RecordingJobService : IJobService
{
    private readonly Dictionary<string, JobInfo> _jobs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, JobOwner?> _owners = new(StringComparer.Ordinal);
    private readonly List<string> _enqueuedIds = [];
    private int _minted;

    public List<EnqueuedJob> Enqueued { get; } = [];

    // Who is asking when a job is enqueued. Cove records that person as the owner of the job.
    public ICurrentPrincipalAccessor? Asking { get; set; }

    // Runs once, before the next job is listed.
    public Action? OnEnqueue { get; set; }

    public string Enqueue(
        string type,
        string description,
        Func<IJobProgress, CancellationToken, Task> work,
        bool exclusive = true)
    {
        var onEnqueue = OnEnqueue;
        OnEnqueue = null;
        onEnqueue?.Invoke();

        var jobId = "job-" + (++_minted).ToString(CultureInfo.InvariantCulture);
        Enqueued.Add(new EnqueuedJob(type, description, exclusive, work));
        _enqueuedIds.Add(jobId);
        _jobs[jobId] = Holding(jobId, type);
        _owners[jobId] = JobOwner.FromPrincipal(Asking?.Current);
        return jobId;
    }

    // Records a job of any type, so a status read can be driven for a foreign one.
    public JobInfo Holding(string jobId, string type)
    {
        var job = new JobInfo(
            jobId, type, "a job", JobStatus.Pending, 0, null, DateTime.UnixEpoch, null, null);
        _jobs[jobId] = job;
        return job;
    }

    // In the order Cove would start them, down to the jobs those jobs queue. A job that throws is a
    // failed job, or a cancelled one where its own token was cancelled, as in Cove. It does not stop
    // the ones behind it.
    public async Task RunQueuedAsync(IJobProgress progress, CancellationToken ct)
    {
        for (var next = 0; next < _enqueuedIds.Count; next++)
        {
            var jobId = _enqueuedIds[next];
            if (_jobs[jobId].Status != JobStatus.Pending)
            {
                continue;
            }

            Mark(jobId, JobStatus.Running);
            try
            {
                await Enqueued[next].Work(progress, ct);
                Mark(jobId, JobStatus.Completed);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                Mark(jobId, JobStatus.Cancelled);
            }
            catch (Exception failure) when (failure is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Mark(jobId, JobStatus.Failed, failure.Message);
            }
        }
    }

    private void Mark(string jobId, JobStatus status, string? error = null)
        => _jobs[jobId] = _jobs[jobId] with { Status = status, Error = error };

    // The host drops a job cancelled before it started without calling its body.
    public bool Cancel(string jobId)
    {
        if (_jobs.GetValueOrDefault(jobId) is not { Status: JobStatus.Pending } pending)
        {
            return false;
        }

        _jobs[jobId] = pending with { Status = JobStatus.Cancelled };
        return true;
    }

    public bool ReorderQueued(string jobId, string? beforeJobId) => false;

    public JobInfo? GetJob(string jobId) => _jobs.GetValueOrDefault(jobId);

    public JobInfo? GetJobFor(JobOwner? owner, string jobId, bool includeAll)
        => includeAll || (owner is not null && _owners.GetValueOrDefault(jobId) == owner) ? GetJob(jobId) : null;

    public IReadOnlyList<JobInfo> GetAllJobs() => [.. _jobs.Values];

    public IReadOnlyList<JobInfo> GetJobHistory() => [];
}
