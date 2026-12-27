using System.Collections.Concurrent;
using Cove.Plugins;

namespace Cove.Extensions.Shared.Testing;

/// <summary>
/// In-memory <see cref="IExtensionStore"/> fake, so an options/store layer can be tested without a
/// running Cove host. Thread-safe, so the store is never itself the source of a race.
/// </summary>
/// <remarks>
/// Each hook is awaited with the key before the operation happens. One that throws stands for a store
/// that failed, and the operation does not happen.
/// </remarks>
public sealed class FakeStore : IExtensionStore
{
    private readonly ConcurrentDictionary<string, string> _values = new(StringComparer.Ordinal);
    private int _setCallCount;

    public Func<string, Task> Reading { get; set; } = _ => Task.CompletedTask;

    public Func<string, Task> Writing { get; set; } = _ => Task.CompletedTask;

    public Func<string, Task> Deleting { get; set; } = _ => Task.CompletedTask;

    /// <summary>Number of writes taken - lets a test prove a read-only path wrote nothing.</summary>
    public int SetCallCount => Volatile.Read(ref _setCallCount);

    /// <summary>Every key passed to <see cref="GetAsync"/>, in order, so a test can prove a key was
    /// never read.</summary>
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
