using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace WhisparrSync;

/// <summary>
/// Storing a value drops every one whose time is over, so the store holds no more than what was
/// stored inside one lifetime.
/// </summary>
internal sealed class ExpiringStore<TKey, TValue>(TimeProvider clock, IEqualityComparer<TKey>? keys = null)
    where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, (DateTimeOffset Until, TValue Value)> _entries = new(keys);

    public bool TryGet(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        if (_entries.TryGetValue(key, out var entry) && clock.GetUtcNow() < entry.Until)
        {
            value = entry.Value;
            return true;
        }

        value = default;
        return false;
    }

    public void Set(TKey key, TValue value, TimeSpan lifetime)
    {
        var now = clock.GetUtcNow();
        foreach (var held in _entries.Where(held => now >= held.Value.Until))
        {
            _entries.TryRemove(held);
        }

        _entries[key] = (now + lifetime, value);
    }

    public void RemoveWhere(Func<TKey, TValue, bool> matches)
    {
        foreach (var held in _entries.Where(held => matches(held.Key, held.Value.Value)))
        {
            _entries.TryRemove(held);
        }
    }
}
