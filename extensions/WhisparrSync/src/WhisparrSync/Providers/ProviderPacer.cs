using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Threading.RateLimiting;

namespace WhisparrSync.Providers;

// One object shared by every request, so it must outlive a request scope. Pacing held per scope
// would let concurrent requests each spend a full allowance.
internal sealed class ProviderPacer(TimeProvider clock) : IDisposable
{
    // A queue rather than a refusal: a paced call waits its turn. The depth bounds how many callers
    // may wait at once, past which a caller is told immediately instead of queueing without limit.
    private const int MaxQueuedRequests = 256;

    private const int SegmentsPerWindow = 11;

    // A reader waits for the answer. A longer pause fails the request at once instead.
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(10);

    // The longest window ThePornDB counts in, so no answer can stop the requests for longer than that.
    private static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(1);

    // The published limits are nine tenths of what ThePornDB states, as Cove's own requests keep to. It
    // shuts out an install that goes past them, so they hold whatever number Cove is configured with.
    private readonly PartitionedRateLimiter<(string Provider, int PerMinute)>[] _limits =
    [
        Configured(),
        PublishedByThePornDb(18, TimeSpan.FromSeconds(10)),
        PublishedByThePornDb(108, TimeSpan.FromMinutes(1)),
    ];

    private readonly ConcurrentDictionary<string, DateTimeOffset> _pausedUntil = new(StringComparer.Ordinal);

    // False where the request is not to be sent: too many wait already, or the provider asked for a
    // longer pause than a reader waits.
    internal async Task<bool> WaitForTurnAsync(string provider, int maxRequestsPerMinute, CancellationToken ct)
    {
        while (true)
        {
            var paused = PauseLeft(provider);
            if (paused > LongestWait)
            {
                return false;
            }

            if (paused > TimeSpan.Zero)
            {
                await Task.Delay(paused, clock, ct).ConfigureAwait(false);
                continue;
            }

            foreach (var limit in _limits)
            {
                using var lease = await limit.AcquireAsync((provider, maxRequestsPerMinute), 1, ct)
                    .ConfigureAwait(false);
                if (!lease.IsAcquired)
                {
                    return false;
                }
            }

            // The provider can have asked for a pause while this request waited.
            if (PauseLeft(provider) <= TimeSpan.Zero)
            {
                return true;
            }
        }
    }

    /// <summary>Holds back every request to <paramref name="provider"/> for as long as it asked.</summary>
    /// <remarks>An answer that states no wait holds nothing back.</remarks>
    internal void PauseFor(string provider, RetryConditionHeaderValue? asked)
    {
        var now = clock.GetUtcNow();
        if ((asked?.Delta ?? asked?.Date - now) is not { } wait)
        {
            return;
        }

        var until = now + (wait < LongestPause ? wait : LongestPause);
        _pausedUntil.AddOrUpdate(provider, until, (_, held) => held > until ? held : until);
    }

    public void Dispose()
    {
        foreach (var limit in _limits)
        {
            limit.Dispose();
        }
    }

    private TimeSpan PauseLeft(string provider)
        => _pausedUntil.TryGetValue(provider, out var until) ? until - clock.GetUtcNow() : TimeSpan.Zero;

    // The whole allowance replenishes once a minute rather than trickling, so a page's reads proceed
    // together. The rate is in the key because the configured number is read per request, and a limiter
    // built for one rate would pace a changed one to the old number.
    private static PartitionedRateLimiter<(string Provider, int PerMinute)> Configured()
        => PartitionedRateLimiter.Create<(string Provider, int PerMinute), (string, int)>(asked =>
            asked.PerMinute <= 0
                ? RateLimitPartition.GetNoLimiter(asked)
                : RateLimitPartition.GetFixedWindowLimiter(
                    asked,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = asked.PerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = MaxQueuedRequests,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    }));

    // The limiter gives a turn back up to one segment early, so its window is one segment longer than
    // the one it has to keep to.
    private static PartitionedRateLimiter<(string Provider, int PerMinute)> PublishedByThePornDb(
        int requests, TimeSpan window)
        => PartitionedRateLimiter.Create<(string Provider, int PerMinute), string>(asked =>
            asked.Provider != ThePornDbCatalogue.ProviderName
                ? RateLimitPartition.GetNoLimiter(asked.Provider)
                : RateLimitPartition.GetSlidingWindowLimiter(
                    asked.Provider,
                    _ => new SlidingWindowRateLimiterOptions
                    {
                        PermitLimit = requests,
                        Window = window * SegmentsPerWindow / (SegmentsPerWindow - 1),
                        SegmentsPerWindow = SegmentsPerWindow,
                        QueueLimit = MaxQueuedRequests,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    }));
}
