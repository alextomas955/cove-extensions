using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Worker;

namespace WhisparrSync;

// IBackgroundExtension is declared here rather than inherited: unlike the data and stateful
// capabilities, FullExtensionBase does not implement it.
public sealed partial class WhisparrSync : IBackgroundExtension
{
    /// <summary>Runs until the host cancels <paramref name="ct"/>.</summary>
    /// <remarks>
    /// The host stops the worker by cancelling the token and then blocking on the returned task, so an
    /// await that cannot be cancelled hangs host shutdown, disable and rebuild rather than failing. The
    /// cancellation leaves here, because the host's catch for it is conditioned on the token being
    /// cancelled.
    /// </remarks>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public Task RunAsync(IServiceProvider services, CancellationToken ct)
        => ActivatorUtilities.CreateInstance<BackgroundWorker>(services).RunAsync(WorkerSchedule.WakePeriod, ct);
}
