using WhisparrSync.Contracts;

namespace WhisparrSync.Monitoring;

/// <summary>
/// Puts the changes that Cove makes to studios in Whisparr one after another. Read the studio inside
/// <c>change</c>: one of the writes sends the whole studio as it was read, and would undo a change made
/// since that read.
/// </summary>
internal sealed class StudioChanges(SerialGate<StudioChanges> gate)
{
    /// <summary>A change of a performer does not wait, because no write sends a whole performer.</summary>
    public Task<T> RunAsync<T>(
        WhisparrEntityKind kind, Func<CancellationToken, Task<T>> change, CancellationToken ct)
        => kind is WhisparrEntityKind.Studio
            ? gate.RunAsync(this, (_, token) => change(token), ct)
            : change(ct);
}
