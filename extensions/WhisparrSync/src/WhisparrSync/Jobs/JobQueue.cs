using System.Globalization;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using IJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Jobs;

/// <summary>Puts the work of this extension in Cove's job list.</summary>
/// <remarks>
/// A job outlives the request that enqueued it, so it runs in a scope of its own. It carries no
/// principal, and Cove's per-principal filters answer an anonymous reader with zero rows and no error,
/// so it runs as System. A job a person started checks what that person may read by itself.
/// </remarks>
internal sealed class JobQueue(
    IJobService jobs, IExtensionServiceScopeFactory scopes, ExtensionIdentity extension)
{
    private readonly Lock _gate = new();

    internal string Enqueue<TJob>(
        string jobId,
        string title,
        Func<TJob, IJobProgress, CancellationToken, Task> run,
        bool exclusive = true)
        where TJob : notnull
        => jobs.Enqueue(
            extension.JobTypePrefix + jobId,
            $"[{extension.Name}] {title}",
            (progress, ct) => RunAsSystem.RunInSystemScopeAsync(
                scopes, services => run(services.GetRequiredService<TJob>(), progress, ct)),
            exclusive);

    /// <summary>
    /// Enqueues the job unless one of its id already has a status in <paramref name="unless"/>, and
    /// answers the one there is.
    /// </summary>
    /// <remarks>
    /// The check and the enqueue are one step: two requests at once would each find no job and start
    /// one.
    /// </remarks>
    internal (string Id, bool Started) EnqueueUnless<TJob>(
        JobStatus[] unless,
        string jobId,
        string title,
        Func<TJob, IJobProgress, CancellationToken, Task> run,
        bool exclusive = true)
        where TJob : notnull
    {
        lock (_gate)
        {
            return Find(jobId, unless) is { } there
                ? (there.Id, false)
                : (Enqueue(jobId, title, run, exclusive), true);
        }
    }

    // Read off the host's own list, so it answers null the moment the job ends.
    internal JobInfo? Find(string jobId, params JobStatus[] statuses)
        => jobs.GetAllJobs().FirstOrDefault(job =>
            string.Equals(job.Type, extension.JobTypePrefix + jobId, StringComparison.Ordinal)
            && statuses.Contains(job.Status));

    // How a job over a selection is named: by how many it holds.
    internal static string Selected(int count, string one, string many)
        => count == 1 ? "1 " + one : string.Create(CultureInfo.InvariantCulture, $"{count} {many}");
}
