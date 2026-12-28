using System.Collections.Concurrent;
using Cove.Plugins;

namespace Cove.Extensions.Shared.Testing;

/// <summary>
/// An in-memory store. Each hook runs before its operation, and one that throws keeps it from happening.
/// </summary>
public sealed class FakeStore : IExtensionStore
{
    private readonly ConcurrentDictionary<string, string> _values = new(StringComparer.Ordinal);
    private int _setCallCount;

    public Func<string, Task> Reading { get; set; } = _ => Task.CompletedTask;

    public Func<string, Task> Writing { get; set; } = _ => Task.CompletedTask;

    public Func<string, Task> Deleting { get; set; } = _ => Task.CompletedTask;

    public int SetCallCount => Volatile.Read(ref _setCallCount);

    public ConcurrentQueue<string> GetKeys { get; } = [];

    public async Task<string?> GetAsync(string key, CancellationToken ct = default)
    {
        GetKeys.Enqueue(key);
        await Reading(key);
        return _values.GetValueOrDefault(key);
    }

    public async Task SetAsync(string key, string value, CancellationToken ct = default)
    {
        await Writing(key);
        Interlocked.Increment(ref _setCallCount);
        _values[key] = value;
    }

    public async Task DeleteAsync(string key, CancellationToken ct = default)
    {
        await Deleting(key);
        _values.TryRemove(key, out _);
    }

    public Task<Dictionary<string, string>> GetAllAsync(CancellationToken ct = default)
        => Task.FromResult(new Dictionary<string, string>(_values, StringComparer.Ordinal));
}
