using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.Logging;

namespace Renamer.Options;

public sealed class OptionsStore(IExtensionStore store, ILogger logger)
    : ExtensionOptionsStore<RenamerOptions>(
        store,
        RenamerOptions.JsonOptions,
        static () => new RenamerOptions(),
        logger,
        static o => o.WithUsableLengthCaps());
