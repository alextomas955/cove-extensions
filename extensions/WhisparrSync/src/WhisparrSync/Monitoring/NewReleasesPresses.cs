using System.Collections.Concurrent;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;

namespace WhisparrSync.Monitoring;

/// <summary>One press of Monitor new releases on performers, for the job that carries it out.</summary>
internal sealed class NewReleasesPress(IEnumerable<int> performers)
{
    private readonly ConcurrentDictionary<int, bool> _wanted =
        new(performers.Distinct().Select(performer => KeyValuePair.Create(performer, true)));

    internal string? JobId { get; set; }

    /// <summary>False once the user chose another monitoring for the performer.</summary>
    internal bool Wants(int performer) => _wanted.ContainsKey(performer);

    internal void GiveUp(int performer) => _wanted.TryRemove(performer, out _);
}

/// <summary>The presses of Monitor new releases on performers whose jobs are not over.</summary>
/// <remarks>
/// Such a job can run for hours, and Unmonitor or Monitor all scenes takes effect at once. The job
/// writes through here, so it does not undo a later choice.
/// </remarks>
internal sealed class NewReleasesPresses(JobQueue jobs, SerialGate<NewReleasesPresses> writes)
{
    private readonly ConcurrentDictionary<NewReleasesPress, bool> _open = new();

    internal async Task<string> EnqueueAsync(
        IEnumerable<int> performers, Func<NewReleasesPress, Task<string>> enqueue)
    {
        // Not left to the job, because Cove does not call the body of one cancelled before it started.
        foreach (var earlier in _open.Keys)
        {
            if (earlier.JobId is { } jobId && jobs.IsOver(jobId))
            {
                _open.TryRemove(earlier, out _);
            }
        }

        // Open before the job is there, so a choice made meanwhile reaches it.
        var press = new NewReleasesPress(performers);
        _open[press] = true;
        try
        {
            return press.JobId = await enqueue(press).ConfigureAwait(false);
        }
        catch
        {
            _open.TryRemove(press, out _);
            throw;
        }
    }

    /// <summary>Called before the write of another choice, which then is the later one.</summary>
    internal Task ChooseOtherwiseAsync(int performer, CancellationToken ct)
        => writes.RunAsync(
            this,
            (own, _) =>
            {
                foreach (var press in own._open.Keys)
                {
                    press.GiveUp(performer);
                }

                return Task.FromResult(true);
            },
            ct);

    internal Task<RefusalKind> WriteAsync(
        NewReleasesPress press,
        int performer,
        Func<CancellationToken, Task<RefusalKind>> write,
        CancellationToken ct)
        => writes.RunAsync(
            this,
            (_, writeCt) => press.Wants(performer)
                ? write(writeCt)
                : Task.FromResult(RefusalKind.MonitoringChangedSince),
            ct);
}
