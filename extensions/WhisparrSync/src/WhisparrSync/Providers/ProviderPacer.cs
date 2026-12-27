using System.Threading.RateLimiting;

namespace WhisparrSync.Providers;

// One limiter shared by every request, so it must outlive a request scope. Pacing held per scope
// would let concurrent requests each spend a full allowance. The whole allowance replenishes once a
// minute rather than trickling, so a page's reads proceed together and the minute's total still
// holds to the configured number.
internal sealed class ProviderPacer : IDisposable
{
    // A queue rather than a refusal: a paced call waits its turn. The depth bounds how many callers
    // may wait at once, past which a caller is told immediately instead of queueing without limit.
    private const int MaxQueuedRequests = 256;

    // The rate is in the key because the configured number is read per request, and a limiter built for
    // one rate would pace a changed one to the old number.
    private readonly PartitionedRateLimiter<(string Provider, int PerMinute)> _configured =
        PartitionedRateLimiter.Create<(string Provider, int PerMinute), (string, int)>(asked =>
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

    internal async Task<bool> WaitForTurnAsync(string provider, int maxRequestsPerMinute, CancellationToken ct)
    {
        using var lease = await _configured
            .AcquireAsync((provider, maxRequestsPerMinute), 1, ct)
            .ConfigureAwait(false);
        return lease.IsAcquired;
    }

    public void Dispose() => _configured.Dispose();
}
