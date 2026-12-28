using System.Collections.Concurrent;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Missing;

/// <summary>
/// One read of an entity's catalogue from Whisparr, with what the metadata source has said of it
/// since. It is held and dropped as one.
/// </summary>
internal sealed class HeldCatalogue(WhisparrAnswer<IReadOnlyList<WhisparrCatalogueScene>> listed)
{
    // Boxed, because two requests can read and write it at once.
    private object? _sourceSize;

    internal WhisparrAnswer<IReadOnlyList<WhisparrCatalogueScene>> Listed => listed;

    /// <summary>Null where the source was not asked, or gave no count.</summary>
    internal int? SourceSize
    {
        get => (int?)_sourceSize;
        set => _sourceSize = value;
    }

    /// <summary>Null where the source was not asked, or did not give them all.</summary>
    internal IReadOnlyList<string>? SourceScenes { get; set; }

    /// <summary>By scene. Null for a scene whose picture the source did not give.</summary>
    internal ConcurrentDictionary<string, string?> Covers { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Holds the catalogue last read from Whisparr, so the count beside a tab, the page under it and a
/// page turn are one read.
/// </summary>
// One slot, so what is held is bounded by a single entity's catalogue. Nothing tells this extension
// that Whisparr changed, so the entry also expires.
//
// The Whisparr and the source it was read under are part of its key. Dropping it when a connection
// is saved would not be enough, because a read in flight at that moment would put the old
// Whisparr's row ids back.
internal sealed class InstanceCatalogueCache(TimeProvider clock)
{
    // Long enough to cover one user's page turns, short enough that a scene added in Whisparr shows
    // up on a deliberate refresh.
    internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    private readonly Lock _gate = new();

    private (string Instance, MetadataSource Source, WhisparrEntityKind Kind,
        string ForeignId, DateTimeOffset HeldAt, HeldCatalogue Catalogue)? _held;

    // How many times what is held was dropped. A read that a drop overtook describes Whisparr from
    // before the write the drop followed, so it is not held.
    private int _dropped;

    private HeldCatalogue? Held(
        WhisparrBinding binding, MetadataSource source, WhisparrEntityKind kind, string foreignId)
    {
        lock (_gate)
        {
            return _held is { } entry
                && string.Equals(entry.Instance, binding.Instance, StringComparison.Ordinal)
                && entry.Source == source
                && entry.Kind == kind
                && string.Equals(entry.ForeignId, foreignId, StringComparison.Ordinal)
                && clock.GetUtcNow() - entry.HeldAt < Lifetime
                    ? entry.Catalogue
                    : null;
        }
    }

    // A list too large to read is held as that refusal: each read would stream the whole list again
    // to refuse it.
    internal async Task<HeldCatalogue> ReadAsync(
        WhisparrBinding binding,
        WhisparrInstance instance,
        MetadataSource source,
        WhisparrEntityKind kind,
        string foreignId,
        CancellationToken ct)
    {
        if (Held(binding, source, kind, foreignId) is { } held)
        {
            return held;
        }

        var dropped = Volatile.Read(ref _dropped);
        var read = new HeldCatalogue(
            await instance.ReadEntityCatalogueAsync(kind, foreignId, ct).ConfigureAwait(false));
        if (read.Listed.Outcome is WhisparrOutcome.Accepted or WhisparrOutcome.TooLarge)
        {
            lock (_gate)
            {
                if (_dropped == dropped)
                {
                    _held = (binding.Instance, source, kind, foreignId, clock.GetUtcNow(), read);
                }
            }
        }

        return read;
    }

    internal void Forget()
    {
        lock (_gate)
        {
            _held = null;
            _dropped++;
        }
    }
}
