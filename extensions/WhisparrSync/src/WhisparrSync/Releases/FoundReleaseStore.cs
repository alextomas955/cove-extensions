using System.Collections.Concurrent;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Releases;

/// <summary><c>Instance</c> is the address of the Whisparr, and <c>RemoteId</c> the scene's ID in its
/// metadata source.</summary>
internal sealed record ReleaseSearchKey(string Instance, string RemoteId);

internal sealed record JudgedRelease(int Id, ReleaseOnInstance Release, ReleaseJudgement Judgement);

/// <summary>What one search ended with. Releases is empty beside a refusal.</summary>
internal sealed record ReleaseSearchEnd(
    RefusalKind Refusal,
    DateTimeOffset At,
    SceneToFind? Scene = null,
    IReadOnlyList<JudgedRelease>? Releases = null,
    bool NoIndexerToAsk = false)
{
    internal string SearchId { get; } = Guid.NewGuid().ToString("N");

    private readonly ConcurrentDictionary<int, ReleaseSending> _sendings = new();

    internal ReleaseSending SendingOf(int releaseId) => _sendings.GetValueOrDefault(releaseId);

    internal bool IsSending => _sendings.Values.Contains(ReleaseSending.Sending);

    /// <summary>False where the release was sent, or is being sent. A second press would download it
    /// twice.</summary>
    internal bool TryBeginSending(int releaseId)
        => _sendings.TryAdd(releaseId, ReleaseSending.Sending)
            || _sendings.TryUpdate(releaseId, ReleaseSending.Sending, ReleaseSending.NotConfirmed);

    internal void EndSending(int releaseId, ReleaseDownloadOutcome outcome)
    {
        if (outcome is ReleaseDownloadOutcome.Sent)
        {
            _sendings[releaseId] = ReleaseSending.Sent;
        }
        else if (outcome is ReleaseDownloadOutcome.NotConfirmed)
        {
            _sendings[releaseId] = ReleaseSending.NotConfirmed;
        }
        else
        {
            _sendings.TryRemove(releaseId, out _);
        }
    }
}

/// <summary>The last search for one scene. End is null until it answered.</summary>
internal sealed record ReleaseSearch(string JobId, SceneToFind Scene, ReleaseSearchEnd? End = null);

/// <summary>Holds the last search for the releases of each scene, in memory.</summary>
/// <remarks>
/// Whisparr downloads only what it found a short time ago, so an older list is of no use and is dropped.
/// That also bounds what this holds. Register it as a singleton: a job fills it in one scope and a request
/// reads it in another.
/// </remarks>
internal sealed class FoundReleaseStore(TimeProvider clock)
{
    // Whisparr keeps each release for half an hour.
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(25);

    // A job can wait behind others for hours before it searches.
    private static readonly TimeSpan JobLifetime = TimeSpan.FromDays(1);

    private readonly ExpiringStore<ReleaseSearchKey, ReleaseSearch> _searches = new(clock);
    private readonly Lock _gate = new();

    /// <summary>
    /// Starts a search unless one for the scene is under way, or a release of the last one is being sent. What
    /// the last one found is dropped.
    /// </summary>
    /// <param name="isUnderWay">Answers for the id of a job.</param>
    /// <param name="enqueue">Answers the id of the job it starts.</param>
    // One step, or two requests at once would each ask every indexer. A job can also end before its id is
    // held here, and End waits for that.
    internal void Begin(
        ReleaseSearchKey key, SceneToFind scene, Func<string, bool> isUnderWay, Func<string> enqueue)
    {
        lock (_gate)
        {
            // The answer to a download is kept with its list, and a second press must not send it again.
            if (Of(key) is { } last && (last.End?.IsSending ?? isUnderWay(last.JobId)))
            {
                return;
            }

            _searches.Set(key, new ReleaseSearch(enqueue(), scene), JobLifetime);
        }
    }

    internal void End(ReleaseSearchKey key, ReleaseSearchEnd end)
    {
        lock (_gate)
        {
            if (Of(key) is { } search)
            {
                _searches.Set(key, search with { End = end }, Lifetime);
            }
        }
    }

    /// <summary>Marks a release of <paramref name="list"/> as being sent.</summary>
    /// <returns>Null where it may be sent now, or else why not.</returns>
    // One step with Begin, or a new search could drop the list between the check and the mark.
    internal ReleaseDownloadOutcome? BeginSending(ReleaseSearchKey key, ReleaseSearchEnd list, int releaseId)
    {
        lock (_gate)
        {
            if (Of(key)?.End?.SearchId != list.SearchId)
            {
                return ReleaseDownloadOutcome.ListIsTooOld;
            }

            return list.TryBeginSending(releaseId) ? null : ReleaseDownloadOutcome.AlreadySent;
        }
    }

    internal ReleaseSearch? Of(ReleaseSearchKey key) => _searches.TryGet(key, out var search) ? search : null;

    /// <summary>Drops <paramref name="list"/>, unless it says that one of its releases is being sent.</summary>
    // A new search can hold the key by now, and its job finds no place for its answer once that is gone.
    internal void Forget(ReleaseSearchKey key, ReleaseSearchEnd list)
    {
        lock (_gate)
        {
            if (Of(key)?.End is { IsSending: false } held && held.SearchId == list.SearchId)
            {
                _searches.RemoveWhere((other, _) => other == key);
            }
        }
    }
}
