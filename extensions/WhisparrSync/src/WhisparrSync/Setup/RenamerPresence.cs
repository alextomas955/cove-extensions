using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync.Setup;

/// <summary>Answers whether the Renamer extension is installed and enabled in this Cove.</summary>
/// <remarks>
/// Asks the host's <see cref="ExtensionManager"/>, which is public in the Cove.Plugins package but is
/// not in Cove's extension guide. The guide's own route between extensions is
/// <c>IExtensionServiceExchange</c>. It does not fit: it answers only for an extension that publishes
/// something, and Renamer publishes nothing, so every installed Renamer would read as absent. A
/// manifest dependency does not fit either, because it would make Renamer required.
/// <para>
/// The host raises no event when an extension is enabled, disabled or removed, so a caller asks at
/// each point of use. It changes nothing through the manager.
/// </para>
/// </remarks>
internal sealed class RenamerPresence(IServiceProvider services)
{
    internal const string RenamerId = "com.alextomas955.renamer";

    /// <summary>Whether Renamer is active, or null where the host supplies no manager to ask.</summary>
    /// <remarks>
    /// Active says nothing about what Renamer renames: its automatic rename is a setting of its own.
    /// </remarks>
    public bool? IsActive()
        // Both questions are needed. The manager reports an extension it has never seen as enabled,
        // and it keeps a disabled one registered.
        => services.GetService<ExtensionManager>() is { } manager
            ? manager.GetExtension(RenamerId) is not null && manager.IsEnabled(RenamerId)
            : null;
}
