using WhisparrSync.Connection;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Addressing;

/// <summary>
/// The root folders Whisparr declares. A delivery names no root folder, so these are read to
/// resolve its path.
/// </summary>
internal sealed class ReportedRootPort(
    WhisparrTargets targets,
    ReportedRootCache cache)
{
    // Empty where Whisparr declares no root folder. Null where nothing was read, so a caller can
    // say nothing about which paths are inside a root.
    public async Task<IReadOnlyList<OfferedRootFolder>?> ReadAsync(CancellationToken ct)
    {
        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return null;
        }

        var address = instance.Binding.Instance;
        if (cache.TryHeld(address, out var held))
        {
            return held;
        }

        // Held whatever it says, so that a burst of deliveries during an outage does not wait out
        // the timeout once per file.
        var roots = (await instance.ReadRootFoldersAsync(ct).ConfigureAwait(false)).Value;
        cache.Hold(address, roots);

        return roots;
    }
}
