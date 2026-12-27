using Cove.Plugins;

namespace WhisparrSync.Renaming;

/// <summary>
/// Answers whether the Renamer extension is installed and enabled in this Cove, and raises the event its
/// automatic rename acts on.
/// </summary>
/// <remarks>
/// Asks the host's <see cref="ExtensionManager"/>, which is public in the Cove.Plugins package but is
/// not in Cove's extension guide. The guide's own route between extensions is
/// <c>IExtensionServiceExchange</c>. It does not fit: it answers only for an extension that publishes
/// something, and Renamer publishes nothing, so every installed Renamer would read as absent. A
/// manifest dependency does not fit either, because it would make Renamer required.
/// <para>
/// The host raises no event when an extension is enabled, disabled or removed, so a caller asks at
/// each point of use.
/// </para>
/// </remarks>
internal sealed class RenamerPresence(ExtensionManager manager)
{
    internal const string RenamerId = "com.alextomas955.renamer";

    /// <summary>Whether Renamer is installed and enabled.</summary>
    /// <remarks>
    /// Active says nothing about what Renamer renames: its automatic rename is a setting of its own.
    /// </remarks>
    public bool IsActive()
        // Both questions are needed. The manager reports an extension it has never seen as enabled,
        // and it keeps a disabled one registered.
        => manager.GetExtension(RenamerId) is not null && manager.IsEnabled(RenamerId);

    // Raises Cove's own event for a saved video, which Renamer's automatic rename listens to. Completes
    // once that rename has, which Cove's own event bus does not tell.
    public Task RaiseUpdatedAsync(int videoId)
        => Task.Run(() => manager.DispatchEventAsync(new ExtensionEvent("video.updated", "video", videoId)));
}
