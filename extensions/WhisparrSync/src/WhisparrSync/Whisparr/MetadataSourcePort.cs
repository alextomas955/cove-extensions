using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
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
internal sealed class MetadataSourcePort(ILogger<MetadataSourcePort> log)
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

    /// <summary>The source the instance at <paramref name="binding"/> reads, and whether it answered.</summary>
    /// <remarks>
    /// The source is null for an instance that did not answer, an answer that could not be read, and
    /// a source this product does not read. A caller refuses on it rather than guessing a source,
    /// because a guess would read every scene in the library as missing.
    /// </remarks>
    public async Task<MetadataSourceReading> ReadAsync(
        WhisparrClientSource instances, WhisparrBinding binding, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instances);
        ArgumentNullException.ThrowIfNull(binding);

        if (_locked.TryGetValue(binding.Instance, out var held))
        {
            return new MetadataSourceReading(held, Answered: true);
        }

        WhisparrResponse answered;
        try
        {
            answered = await instances(binding).ReadMetadataSourceAsync(ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            var repeated = string.Equals(
                Interlocked.Exchange(ref _unanswered, binding.Instance),
                binding.Instance,
                StringComparison.OrdinalIgnoreCase);
            var classified = WhisparrSyncLog.Classify(failure);
            WhisparrSyncLog.MetadataSourceReadContained(
                log,
                repeated ? LogLevel.Debug : LogLevel.Warning,
                classified,
                binding.BaseAddress.Host);
            return new MetadataSourceReading(null, Answered: false);
        }

        Volatile.Write(ref _unanswered, null);
        if (MetadataSourceIn(answered) is not { } reading)
        {
            return new MetadataSourceReading(null, Answered: true)
            {
                StatusCode = answered.StatusCode,
            };
        }

        if (reading.Locked)
        {
            _locked[binding.Instance] = reading.Source;
        }

        return new MetadataSourceReading(reading.Source, Answered: true);
    }

    // The scene source a metadata source answer names, and whether the instance has locked it.
    // Null where the answer is not one, or names a source this product does not read.
    private static (MetadataSource Source, bool Locked)? MetadataSourceIn(WhisparrResponse answered)
    {
        if (answered.Outcome() is not MonitorRefusalKind.None
            || WhisparrPayloadReader.ObjectIn(answered.Body) is not { } body)
        {
            return null;
        }

        var locked = WhisparrPayloadReader.Flag(body, "locked") == true;
        return SourceNamed(body["sceneMetadataSource"]) is { } source ? (source, locked) : null;
    }

    private static MetadataSource? SourceNamed(JsonNode? member)
    {
        if (member is not JsonValue value || !value.TryGetValue<string>(out var named))
        {
            return null;
        }

        if (string.Equals(named, "stashDb", StringComparison.OrdinalIgnoreCase))
        {
            return MetadataSource.StashDb;
        }

        return string.Equals(named, "tpdb", StringComparison.OrdinalIgnoreCase)
            ? MetadataSource.ThePornDb
            : null;
    }
}

/// <summary>A metadata source read: the source, and whether the instance answered at all.</summary>
/// <remarks>
/// Answered is false only where no whole answer arrived, which a caller reports as the instance not
/// being reached rather than as the instance refusing. StatusCode is the status of an answer that
/// named no source. KeyRejected is true where the instance answered that it does not accept the
/// stored key.
/// </remarks>
internal sealed record MetadataSourceReading(MetadataSource? Source, bool Answered)
{
    public int? StatusCode { get; init; }

    public bool KeyRejected => WhisparrResponse.KeyRejectedBy(StatusCode);
}
