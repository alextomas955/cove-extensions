using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Worker;

namespace WhisparrSync;

// FullExtensionBase does not implement IBackgroundExtension.
public sealed partial class WhisparrSync : IBackgroundExtension
{
    /// <summary>
    /// Cove stops the worker by cancelling the token and then blocking on the returned task, so an
    /// await that cannot be cancelled hangs Cove's shutdown, disable and rebuild. Let the
    /// cancellation leave here, because Cove expects it.
    /// </summary>
    public Task RunAsync(IServiceProvider services, CancellationToken ct)
        => ActivatorUtilities.CreateInstance<BackgroundWorker>(services).RunAsync(WorkerSchedule.WakePeriod, ct);
}
