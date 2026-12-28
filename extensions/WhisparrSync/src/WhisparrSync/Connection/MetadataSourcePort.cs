using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>Which metadata source the connected Whisparr identifies scenes by.</summary>
/// <remarks>
/// An answer Whisparr states as locked is held for the address, because Whisparr refuses to change
/// a locked source. <see cref="Forget"/> covers another Whisparr at the same address. An unlocked
/// answer is asked again on the next request.
/// </remarks>
internal sealed class MetadataSourcePort
{
    private readonly ConcurrentDictionary<string, MetadataSource> _locked =
        new(StringComparer.OrdinalIgnoreCase);

    // The address whose last read got no answer, so a Whisparr that stays down is logged at warning
    // once and at debug after that.
    private string? _unanswered;

    public void Forget(WhisparrBinding binding)
    {
        _locked.TryRemove(binding.Instance, out _);
    }

    /// <summary>
    /// Null where the source could not be read or is not one this extension reads. Refuse on null
    /// and never guess, because a guess reads every scene in the library as missing.
    /// </summary>
    public async Task<WhisparrAnswer<MetadataSource?>> ReadAsync(
        WhisparrInstance instance, CancellationToken ct)
    {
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
