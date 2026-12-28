using Microsoft.Extensions.Logging;

namespace WhisparrSync.Diagnostics;

internal static class Containment
{
    /// <summary>
    /// False where the failure is the caller being stopped, which has to end as cancelled. A
    /// request that runs out of time raises the same type, so the caller's own token tells the two
    /// apart.
    /// </summary>
    internal static bool IsNotShutdown(Exception failure, CancellationToken ct)
        => failure is not OperationCanceledException || !ct.IsCancellationRequested;

    /// <summary>Runs a step whose failure is logged and then passed over.</summary>
    internal static async Task<T> RunAsync<T>(
        Func<Task<T>> step, T whenContained, Action<ILogger, Exception> report, ILogger log, CancellationToken ct)
    {
        try
        {
            return await step().ConfigureAwait(false);
        }
        catch (Exception failure) when (IsNotShutdown(failure, ct))
        {
            report(log, failure);
            return whenContained;
        }
    }

    internal static async Task RunAsync(
        Func<Task> step, Action<ILogger, Exception> report, ILogger log, CancellationToken ct)
        => await RunAsync<object?>(
                async () =>
                {
                    await step().ConfigureAwait(false);
                    return null;
                },
                null,
                report,
                log,
                ct)
            .ConfigureAwait(false);
}
