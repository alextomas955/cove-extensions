using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.Logging;

namespace WhisparrSync.Options;

internal sealed class OptionsStore(
    IExtensionStore store,
    ILogger logger)
    : ExtensionOptionsStore<WhisparrSyncOptions>(
        store,
        WhisparrSyncOptions.JsonOptions,
        static () => new WhisparrSyncOptions(),
        logger);
