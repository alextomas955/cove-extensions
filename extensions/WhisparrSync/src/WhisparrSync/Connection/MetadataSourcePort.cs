using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>
/// Which metadata source the connected Whisparr identifies scenes by, and whether this extension works
/// with its version.
/// </summary>
/// <remarks>
/// An answer Whisparr states as locked is held for the address, because Whisparr refuses to change
/// a locked source. <see cref="Forget"/> covers another Whisparr at the same address. An unlocked
/// answer is asked again on the next request.
/// <para>
/// A supported version is held for the address, and each setup check says again what it found. One that
/// is too old is asked for again on the next request, because the user can update Whisparr at any time.
/// </para>
/// </remarks>
internal sealed class MetadataSourcePort
{
    private readonly ConcurrentDictionary<string, MetadataSource> _locked =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, bool> _supported = new(StringComparer.OrdinalIgnoreCase);

    // The address whose last read got no answer, so a Whisparr that stays down is logged at warning
    // once and at debug after that.
    private string? _unanswered;

    public void Forget(WhisparrBinding binding)
    {
        _locked.TryRemove(binding.Instance, out _);
    }

    public void HoldSupported(WhisparrBinding binding, bool supported)
    {
        if (supported)
        {
            _supported[binding.Instance] = true;
        }
        else
        {
            _supported.TryRemove(binding.Instance, out _);
        }
    }

    /// <summary>Accepted only where this extension works with the version.</summary>
    /// <param name="again">Asks Whisparr even where a supported version is held.</param>
    public async Task<WhisparrAnswer> ReadVersionAsync(
        WhisparrInstance instance, bool again, CancellationToken ct)
    {
        if (!again && _supported.ContainsKey(instance.Binding.Instance))
        {
            return new WhisparrAnswer(WhisparrOutcome.Accepted, null);
        }

        var answered = await instance.ReadStatusAsync(ct).ConfigureAwait(false);
        if (answered.Value is not { } status)
        {
            return answered;
        }

        var tooOld = ConnectionFailureClassifier.IsTooOld(status.Version);
        HoldSupported(instance.Binding, supported: !tooOld);
        return tooOld ? new WhisparrAnswer(WhisparrOutcome.VersionTooOld, null) : answered;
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
