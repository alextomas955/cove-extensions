using Cove.Core.Auth;
using Cove.Core.Interfaces;

namespace Renamer.Jobs;

internal sealed class JobQueue(IJobService jobs, string extensionId, string extensionName)
{
    private readonly string _typePrefix = "ext:" + extensionId + ":";

    // Exclusive, because two runs at once would plan against each other's old state.
    internal string Enqueue(
        string name, string title, Func<Cove.Plugins.IJobProgress, CancellationToken, Task> run)
        => jobs.Enqueue(
            _typePrefix + name,
            $"[{extensionName}] {title}",
            (progress, ct) => run(new HostProgress(progress), ct),
            exclusive: true);

    // Null when this caller may not see the run or it is not this extension's. A run is visible only to the
    // account that started it, because its progress and errors name items in that account's library.
    //
    // With authentication off Cove gives every request one System principal, which has no owner. Asking by
    // owner would then hide the run from the only user there is.
    internal JobInfo? Find(CovePrincipal? caller, string jobId)
    {
        var owner = JobOwner.FromPrincipal(caller);
        var job = owner is null ? jobs.GetJob(jobId) : jobs.GetJobFor(owner, jobId, includeAll: false);
        return job is not null && IsOurs(job) ? job : null;
    }

    internal void CancelAll()
    {
        foreach (var job in jobs.GetAllJobs().Where(IsOurs))
        {
            jobs.Cancel(job.Id);
        }
    }

    private bool IsOurs(JobInfo job) => job.Type.StartsWith(_typePrefix, StringComparison.Ordinal);

    private sealed class HostProgress(IJobProgress core) : Cove.Plugins.IJobProgress
    {
        public void Report(double percent, string? message = null) => core.Report(percent, message);
    }
}
