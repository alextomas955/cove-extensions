using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace WhisparrSync.Options;

/// <summary>
/// Persists <see cref="WhisparrSyncOptions"/> as a single JSON blob under the <c>"options"</c> key.
/// </summary>
public sealed class OptionsStore(
    IExtensionStore store,
    ILogger? logger = null)
    : ExtensionOptionsStore<WhisparrSyncOptions>(
        store,
        WhisparrSyncOptions.JsonOptions,
        static () => new WhisparrSyncOptions(),
        logger ?? NullLogger.Instance)
{
    /// <summary>
    /// Loads the persisted options and reports whether they were bound from the stored blob.
    /// </summary>
    /// <remarks>
    /// The base load answers a blob the model cannot bind with defaults, which reads exactly as a
    /// store nobody has written to yet. A writer that cannot tell those apart folds onto the
    /// defaults and saves them over the stored configuration. <c>Bound</c> is false only for that
    /// unbindable blob; a store that has never been written to is bound.
    /// </remarks>
    public Task<(WhisparrSyncOptions Options, bool Bound)> LoadBoundAsync(
        CancellationToken ct = default)
        => LoadReportedAsync(ct);
}
