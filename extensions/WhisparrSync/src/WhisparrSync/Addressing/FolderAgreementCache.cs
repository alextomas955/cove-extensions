using System.Collections.Concurrent;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Addressing;

// One entry per Whisparr address and Cove library root, so it does not grow with the library.
//
// An entry is good only for the Whisparr and the entered path it was read under, so a change to
// either is in force on the next run. Everything else expires, because Whisparr never reports that
// a root was added or mounted again.
//
// A setup reading and another try of an import forget the refusals, because the user may just have
// fixed a root. They keep the agreements: one can rest on a file that has since left the library
// path, and nothing could establish it again.
internal sealed class FolderAgreementCache(TimeProvider clock)
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    // Shorter than Lifetime, so that a mount that came back is noticed soon, and longer than one
    // run's folder loop, so that a run does not probe again for each folder.
    internal static readonly TimeSpan RefusedLifetime = TimeSpan.FromMinutes(2);

    private readonly ExpiringStore<
        (string Instance, string CoveRoot), (string? Stated, FolderAgreementReading Reading)>
        _readings = new(clock);

    private readonly ConcurrentDictionary<
        (string Instance, string CoveRoot), (string? Stated, FolderAgreementReading Reading)>
        _agreed = new();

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
    {
        _readings.Set(
            KeyFor(instance, coveRoot),
            (stated, reading),
            reading.Refusal is null ? Lifetime : RefusedLifetime);
        if (reading.Refusal is null)
        {
            _agreed[KeyFor(instance, coveRoot)] = (stated, reading);
        }
    }

    /// <summary>
    /// The last agreement, however long ago. For a library path that has no file any more, because Whisparr is
    /// still to be told that its last file was deleted.
    /// </summary>
    internal FolderAgreementReading? LastAgreed(WhisparrInstance instance, string coveRoot, string? stated)
        => _agreed.TryGetValue(KeyFor(instance, coveRoot), out var held)
            && string.Equals(held.Stated, stated, StringComparison.Ordinal)
                ? held.Reading
                : null;

    internal void ForgetRefusals(string instance)
        => _readings.RemoveWhere((key, held) => held.Reading.Refusal is not null
            && string.Equals(key.Instance, instance, StringComparison.Ordinal));

    private static (string Instance, string CoveRoot) KeyFor(
        WhisparrInstance instance, string coveRoot)
        => (instance.Binding.Instance, coveRoot);
}
