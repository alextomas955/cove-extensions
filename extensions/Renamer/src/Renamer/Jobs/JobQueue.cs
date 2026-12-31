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
