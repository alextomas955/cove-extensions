using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using WhisparrSync.Identity;

namespace WhisparrSync.Whisparr;

/// <summary>Which metadata source a connected instance identifies scenes by.</summary>
/// <remarks>
/// Every identity read and every provider catalogue follows this answer: a scene's foreign id is the
/// identifier that one source issued, and an identifier from the other source matches nothing.
/// <para>
/// An answer the instance states as locked is held for the address and never asked again, because
/// the instance refuses to change a locked source. An unlocked answer is used for the request that
/// read it and asked again on the next one.
/// </para>
/// </remarks>
internal sealed class MetadataSourcePort(ILogger<MetadataSourcePort> log)
{
    // Keyed by address. A binding is built only from the stored connection, so the set holds the
    // addresses that connection has named.
    private readonly ConcurrentDictionary<string, MetadataSource> _locked =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The source the instance at <paramref name="binding"/> reads, or null where none was read.</summary>
    /// <remarks>
    /// Null covers an instance that did not answer, an answer that could not be read, and a source
    /// this product does not read. A caller refuses on it rather than guessing a source, because a
    /// guess would read every scene in the library as missing.
    /// </remarks>
    public async Task<MetadataSource?> ReadAsync(
        IWhisparrInstanceFactory instances, WhisparrBinding binding, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instances);
        ArgumentNullException.ThrowIfNull(binding);

        if (_locked.TryGetValue(binding.Instance, out var held))
        {
            return held;
        }

        WhisparrResponse answered;
        try
        {
            answered = await instances.Bound(binding).ReadMetadataSourceAsync(ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (
            failure is HttpRequestException or IOException
            || (failure is TaskCanceledException && !ct.IsCancellationRequested))
        {
            WhisparrSyncLog.MetadataSourceReadContained(
                log, WhisparrSyncLog.Classify(failure), binding.BaseAddress.Host);
            return null;
        }

        if (WhisparrPayloadReader.MetadataSourceIn(answered) is not { } reading)
        {
            return null;
        }

        if (reading.Locked)
        {
            _locked[binding.Instance] = reading.Source;
        }

        return reading.Source;
    }
}
