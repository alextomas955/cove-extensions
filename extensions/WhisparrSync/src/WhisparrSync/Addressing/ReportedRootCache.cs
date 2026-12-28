using WhisparrSync.Whisparr;

namespace WhisparrSync.Addressing;

// Whisparr's last answer about its root folders, so that a stream of deliveries costs one request
// and not one per file. Keyed by address, because another Whisparr has other roots. An entry
// expires, because Whisparr never reports that a root was added.
internal sealed class ReportedRootCache(TimeProvider clock)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    // Shorter than Lifetime, so that a Whisparr that came back is noticed soon, and longer than one
    // request's timeout, so that an outage does not cost a request per delivery.
    internal static readonly TimeSpan NothingToReadLifetime = TimeSpan.FromSeconds(30);

    private readonly ExpiringStore<string, IReadOnlyList<OfferedRootFolder>?> _roots = new(clock);

    // The roots are null on a held reading that established nothing, which is not an empty list.
    internal bool TryHeld(string instance, out IReadOnlyList<OfferedRootFolder>? roots)
        => _roots.TryGet(instance, out roots);

    internal void Hold(string instance, IReadOnlyList<OfferedRootFolder>? roots)
        => _roots.Set(instance, roots, roots is null ? NothingToReadLifetime : Lifetime);

    // For a caller that asks because the user may just have changed the roots.
    internal void Forget(string instance)
        => _roots.RemoveWhere((held, _) => string.Equals(held, instance, StringComparison.Ordinal));
}
