using Cove.Core.Auth;
using Cove.Core.Interfaces;

namespace Renamer.Jobs;

/// <summary>Puts the runs of this extension in Cove's job list, and finds them there.</summary>
internal sealed class JobQueue(IJobService jobs, string extensionId, string extensionName)
{
    private readonly string _typePrefix = "ext:" + extensionId + ":";

    // Exclusive: a rename changes disk and database, so two runs at once could plan against each
    // other's stale snapshots or target the same paths.
    internal string Enqueue(
        string name, string title, Func<Cove.Plugins.IJobProgress, CancellationToken, Task> run)
        => jobs.Enqueue(
            _typePrefix + name,
            $"[{extensionName}] {title}",
            (progress, ct) => run(new HostProgress(progress), ct),
            exclusive: true);

    // The run, or null for one this caller may not see or that is not this extension's.
    //
    // Asked for by owner where the host gives this caller one. A job's progress, sub-task text and
    // error name what someone is doing with their own library, and the host records the enqueueing
    // principal on every job started from a request, so a run is readable by the caller who started
    // it and reads as 404 to anyone else.
    //
    // With authentication disabled the host hands every request one bypass principal of kind
    // System, which JobOwner declines to name an owner for, so neither the job nor the reader has
    // one and asking by owner would refuse the only user there is. The unscoped read then
    // withholds nothing from anybody, because there is nobody else.
    internal JobInfo? Find(CovePrincipal? caller, string jobId)
    {
        var owner = JobOwner.FromPrincipal(caller);
        var job = owner is null ? jobs.GetJob(jobId) : jobs.GetJobFor(owner, jobId, includeAll: false);
        return job is not null && job.Type.StartsWith(_typePrefix, StringComparison.Ordinal) ? job : null;
    }

    // Adapts the progress Cove hands a job to the one the runs report to.
    private sealed class HostProgress(IJobProgress core) : Cove.Plugins.IJobProgress
    {
        public void Report(double percent, string? message = null) => core.Report(percent, message);
    }
}
