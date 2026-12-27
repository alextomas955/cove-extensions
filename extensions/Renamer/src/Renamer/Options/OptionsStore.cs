using System.Text.Json;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.Logging;

namespace Renamer.Options;

/// <summary>
/// Persists <see cref="RenamerOptions"/> as a single JSON blob under the <c>"options"</c> key.
/// </summary>
public sealed class OptionsStore(IExtensionStore store, ILogger logger)
    : ExtensionOptionsStore<RenamerOptions>(
        store,
        RenamerOptions.JsonOptions,
        static () => new RenamerOptions(),
        logger,
        static o => o.WithUsableLengthCaps())
{
    // Reads the unsaved options a dry run carries. Returns null when the blob is absent, blank or
    // unparseable, so a corrupt one falls back to the saved options and does not fail the scan. A blob
    // that binds gets the repair a saved load gets.
    internal RenamerOptions? ParseUnsaved(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var bound = JsonSerializer.Deserialize<RenamerOptions>(json, RenamerOptions.JsonOptions);
            return bound is null ? null : Repair(bound);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
