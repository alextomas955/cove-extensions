using WhisparrSync.Whisparr;

namespace WhisparrSync.Addressing;

// A singleton, bounded by construction: one entry per instance address and configured library root,
// both operator-created. Nothing per folder, file or entity joins it.
//
// An entry is good only for what it was established from: the instance it was read off and the
// stored path, if any, it was read under. A change to either misses the entry instead of waiting
// out its expiry, so a withdrawn or changed path is out of use on the next run. Everything else
// the reading depends on expires rather than being noticed, because a root added or remounted in
// Whisparr is a change this extension is never told about. A setup reading forgets the instance's
// refusals, because the person asking may just have fixed a root. It keeps the agreements: one
// can rest on a file that has since left the library path, and nothing could establish it again.
internal sealed class FolderAgreementCache(TimeProvider clock)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    // Shorter than Lifetime: a refusal says only that asking is not currently worth doing, and a
    // mount that came back has to be noticed within a run or two. It still outlives one run's
    // folder loop, so a run over thousands of folders cannot re-probe per folder.
    internal static readonly TimeSpan RefusedLifetime = TimeSpan.FromMinutes(2);

    private readonly ExpiringStore<
        (string Instance, string CoveRoot), (string? Stated, FolderAgreementReading Reading)>
        _readings = new(clock);

    internal FolderAgreementReading? Held(
        WhisparrInstance instance, string coveRoot, string? stated)
        => _readings.TryGet(KeyFor(instance, coveRoot), out var held)
            && string.Equals(held.Stated, stated, StringComparison.Ordinal)
                ? held.Reading
                : null;

    internal void Hold(
        WhisparrInstance instance,
        string coveRoot,
        string? stated,
        FolderAgreementReading reading)
        => _readings.Set(
            KeyFor(instance, coveRoot),
            (stated, reading),
            reading.Refusal is null ? Lifetime : RefusedLifetime);

    internal void ForgetRefusals(string instance)
        => _readings.RemoveWhere((key, held) => held.Reading.Refusal is not null
            && string.Equals(key.Instance, instance, StringComparison.Ordinal));

    // Keyed on the instance the reading came from, because what it holds is that instance's own
    // root, and on the Cove root it was read for.
    private static (string Instance, string CoveRoot) KeyFor(
        WhisparrInstance instance, string coveRoot)
        => (instance.Binding.Instance, coveRoot);
}
