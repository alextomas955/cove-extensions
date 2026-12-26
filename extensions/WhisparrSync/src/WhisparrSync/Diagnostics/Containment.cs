using Microsoft.Extensions.Logging;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Diagnostics;

/// <summary>Which failures a step may contain so that the work around it goes on.</summary>
internal static class Containment
{
    // What most requests to Whisparr are about.
    internal const string Entities = "a scene, studio or performer";

    /// <summary>False where the failure is the caller being stopped.</summary>
    /// <remarks>
    /// A shutdown has to end as cancelled, never as a failure. A request that runs out of time raises
    /// the same type, so the caller's own token tells the two apart.
    /// </remarks>
    internal static bool IsNotShutdown(Exception failure, CancellationToken ct)
        => failure is not OperationCanceledException || !ct.IsCancellationRequested;

    /// <summary>What Whisparr answered, or null where no whole answer arrived, which is logged once.</summary>
    /// <remarks>Counting a request that got no answer is left to the caller.</remarks>
    internal static async Task<T?> AnswerOrNullAsync<T>(
        Func<Task<T>> ask, string subject, WhisparrBinding binding, ILogger log, CancellationToken ct)
        where T : class
    {
        try
        {
            return await ask().ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.NoUsableAnswer(
                log, LogLevel.Warning, subject, binding.BaseAddress.Host, WhisparrSyncLog.Classify(failure));
            return null;
        }
    }
}
