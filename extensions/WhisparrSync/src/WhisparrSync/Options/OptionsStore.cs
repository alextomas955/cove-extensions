using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.Logging;

namespace WhisparrSync.Options;

/// <summary>
/// Persists <see cref="WhisparrSyncOptions"/> as a single JSON blob under the <c>"options"</c> key.
/// </summary>
internal sealed class OptionsStore(
    IExtensionStore store,
    ILogger logger)
    : ExtensionOptionsStore<WhisparrSyncOptions>(
        store,
        WhisparrSyncOptions.JsonOptions,
        static () => new WhisparrSyncOptions(),
        logger);
