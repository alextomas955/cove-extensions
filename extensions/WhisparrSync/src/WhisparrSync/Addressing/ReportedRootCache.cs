using WhisparrSync.Whisparr;

namespace WhisparrSync.Addressing;

// Holds what each instance last said about its roots, so a stream of deliveries costs one outbound
// request rather than one per file. A singleton. An entry is keyed by the resolved address, because
// an instance that moved answers about its own roots and not the previous one's.
//
// An entry expires on its own rather than being invalidated by a writer, because a root added in
// Whisparr is a change this extension is never told about.
internal sealed class ReportedRootCache(TimeProvider clock)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    // Shorter than Lifetime: this reading says only that asking is not currently worth doing, and
    // an instance that came back has to be noticed within a wake or two. It still outlives one
    // request's timeout, so a burst during an outage cannot re-probe per delivery.
    internal static readonly TimeSpan NothingToReadLifetime = TimeSpan.FromSeconds(30);

    private readonly ExpiringStore<string, IReadOnlyList<OfferedRootFolder>?> _roots = new(clock);

    // The roots are null on a held reading nothing could be established from, which is a different
    // fact from an instance declaring none.
    internal bool TryHeld(string instance, out IReadOnlyList<OfferedRootFolder>? roots)
        => _roots.TryGet(instance, out roots);

    internal void Hold(string instance, IReadOnlyList<OfferedRootFolder>? roots)
        => _roots.Set(instance, roots, roots is null ? NothingToReadLifetime : Lifetime);

    // For a reader asking about the roots because they may just have changed them.
    internal void Forget(string instance)
        => _roots.RemoveWhere((held, _) => string.Equals(held, instance, StringComparison.Ordinal));
}
