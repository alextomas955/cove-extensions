using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using WhisparrSync.Identity;

namespace WhisparrSync.Whisparr;

/// <summary>Which metadata source a connected instance identifies scenes by.</summary>
/// <remarks>
/// Every identity read and every provider catalogue follows this answer: a scene's foreign id is the
/// identifier that one source issued, and an identifier from the other source matches nothing.
/// <para>
/// An answer the instance states as locked is held for the address, because the instance refuses to
/// change a locked source. It is asked again only after <see cref="Forget"/>, which covers another
/// instance taking over the address. An unlocked answer is used for the request that read it and
/// asked again on the next one.
/// </para>
/// </remarks>
internal sealed class MetadataSourcePort
{
    // Keyed by address. A binding is built only from the stored connection, so the set holds the
    // addresses that connection has named.
    private readonly ConcurrentDictionary<string, MetadataSource> _locked =
        new(StringComparer.OrdinalIgnoreCase);

    // The address whose last read got no answer, so an instance that stays down is logged at warning
    // once and at debug on every read after. Cleared by any answer.
    private string? _unanswered;

    /// <summary>Drops the held answer for <paramref name="binding"/>, so the next read asks.</summary>
    public void Forget(WhisparrBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        _locked.TryRemove(binding.Instance, out _);
    }

    /// <summary>The source <paramref name="instance"/> reads, and whether it answered.</summary>
    /// <remarks>
    /// The source is null for an instance that did not answer, an answer that could not be read, and
    /// a source this product does not read. A caller refuses on it rather than guessing a source,
    /// because a guess would read every scene in the library as missing.
    /// </remarks>
    public async Task<WhisparrAnswer<MetadataSource?>> ReadAsync(
        WhisparrInstance instance, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instance);

        var binding = instance.Binding;
        if (_locked.TryGetValue(binding.Instance, out var held))
        {
            return new WhisparrAnswer<MetadataSource?>(WhisparrOutcome.Accepted, null, held);
        }

        var answered = await instance.ReadMetadataSourceAsync(LevelOfLost, ct).ConfigureAwait(false);
        if (answered.Outcome is not WhisparrOutcome.NoAnswer)
        {
            Volatile.Write(ref _unanswered, null);
        }

        if (answered.Value is { Locked: true } stated)
        {
            _locked[binding.Instance] = stated.Source;
        }

        return answered.Read(MetadataSource? (read) => read.Source);

        LogLevel LevelOfLost()
            => string.Equals(
                Interlocked.Exchange(ref _unanswered, binding.Instance),
                binding.Instance,
                StringComparison.OrdinalIgnoreCase)
                ? LogLevel.Debug
                : LogLevel.Warning;
    }
}
