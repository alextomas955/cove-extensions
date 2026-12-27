using WhisparrSync.Connection;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Addressing;

/// <summary>
/// The library roots a Whisparr instance declares for itself.
/// </summary>
/// <remarks>
/// An import delivery names no root folder under any spelling, so the roots are read from the
/// instance to resolve a reported path against the host's library.
/// <para>
/// Answers from a shared reading rather than asking per call. A delivery arrives per file, so an
/// outbound request per call would be a per-file cost on an input the size of the library.
/// </para>
/// </remarks>
internal sealed class ReportedRootPort(
    WhisparrTargets targets,
    ReportedRootCache cache)
{
    // The roots the configured instance declares, an empty list where it declares none, or null
    // where the list could not be established at all. Null rather than throwing on an unreachable
    // or unconfigured instance: the caller refuses either way, and a named refusal beats an
    // exception it has to classify. Null is distinct from empty. Empty is the instance declaring no
    // root; null says nothing was established, and a caller can draw no containment conclusion from
    // a list nobody read.
    public async Task<IReadOnlyList<OfferedRootFolder>?> ReadAsync(CancellationToken ct)
    {
        // Resolved before the cache is consulted, because an entry answers for the instance it was
        // read from. Resolving reads the credential row and makes no outbound request, so a stream
        // of deliveries still costs one call to the instance rather than one per file.
        if (await targets.ClientAsync(ct).ConfigureAwait(false) is not { } instance)
        {
            return null;
        }

        var address = instance.Binding.Instance;
        if (cache.TryHeld(address, out var held))
        {
            return held;
        }

        // Held whatever it says. An instance that declares none is asked at the same rate as one that
        // declares several, and a burst of deliveries during an outage does not re-pay the client's
        // timeout and retry once per file inside the inbound request pipeline.
        var roots = (await instance.ReadRootFoldersAsync(ct).ConfigureAwait(false)).Value;
        cache.Hold(address, roots);

        return roots;
    }
}
