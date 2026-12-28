using System.Collections.Concurrent;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;

namespace WhisparrSync.Monitoring;

/// <summary>
/// The performers whose newest choice in Cove is Monitor new releases, while the job of that press
/// is not over.
/// </summary>
/// <remarks>
/// The job can run for hours, and Unmonitor or Monitor all scenes takes effect at once. The job
/// writes through here, so it does not undo a later choice.
/// </remarks>
internal sealed class NewReleasesPresses(JobQueue jobs, SerialGate<NewReleasesPresses> writes)
{
    // Names no job, so the next press removes what it marks.
    private const string NeverEnqueued = "";

    private readonly ConcurrentDictionary<int, Press> _newest = new();

    /// <summary>The job that <paramref name="enqueue"/> starts calls <see cref="End"/>.</summary>
    internal async Task<string> EnqueueAsync(IReadOnlyList<int> performers, Func<Press, Task<string>> enqueue)
    {
        // Cove does not call the body of a job that was cancelled before it started.
        foreach (var held in _newest)
        {
            if (held.Value.JobId is { } jobId && jobs.IsOver(jobId))
            {
                _newest.TryRemove(held);
            }
        }

        var press = new Press(performers);
        foreach (var performer in performers)
        {
            _newest[performer] = press;
        }

        try
        {
            return press.JobId = await enqueue(press).ConfigureAwait(false);
        }
        catch
        {
            // Not removed, because an earlier job of the same choice can still be running.
            press.JobId = NeverEnqueued;
            throw;
        }
    }

    internal void End(Press press)
    {
        foreach (var performer in press.Performers)
        {
            _newest.TryRemove(new KeyValuePair<int, Press>(performer, press));
        }
    }

    /// <summary>Called before the write of another choice, which then is the later one.</summary>
    internal Task ChooseOtherwiseAsync(int performer, CancellationToken ct)
        => writes.RunAsync(this, (own, _) => Task.FromResult(own._newest.TryRemove(performer, out var _)), ct);

    internal bool AreNewest(int performer) => _newest.ContainsKey(performer);

    internal Task<RefusalKind> WriteAsync(
        int performer, Func<CancellationToken, Task<RefusalKind>> write, CancellationToken ct)
        => writes.RunAsync(
            this,
            (own, writeCt) => own.AreNewest(performer)
                ? write(writeCt)
                : Task.FromResult(RefusalKind.MonitoringChangedSince),
            ct);

    internal sealed class Press(IReadOnlyList<int> performers)
    {
        internal IReadOnlyList<int> Performers => performers;

        internal string? JobId { get; set; }
    }
}
