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

    /// <summary>
    /// Carries out another choice, which withdraws the earlier presses for a performer. They stand
    /// where the choice was refused, so their job still finishes.
    /// </summary>
    internal Task<T> ChooseOtherwiseAsync<T>(
        WhisparrEntityKind kind,
        int coveId,
        Func<CancellationToken, Task<T>> choose,
        Func<T, RefusalKind> refusalOf,
        CancellationToken ct)
    {
        // Neither gets the caller's token: a browser that leaves the page after Whisparr took the choice
        // would lose the job that follows it, and keep the presses.
        if (kind is not WhisparrEntityKind.Performer)
        {
            return choose(CancellationToken.None);
        }

        // Read before the wait, because a press made during it is the later choice.
        NewReleasesPress[] earlier = [.. _open.Keys];
        return writes.RunAsync(
            this,
            async (_, _) =>
            {
                var chosen = await choose(CancellationToken.None).ConfigureAwait(false);
                if (refusalOf(chosen) is RefusalKind.None or RefusalKind.InstanceDidNotReportTheChange)
                {
                    foreach (var press in earlier)
                    {
                        press.GiveUp(coveId);
                    }
                }

                return chosen;
            },
            ct);
    }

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
