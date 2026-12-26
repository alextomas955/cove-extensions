using Microsoft.Extensions.Logging;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Options;

/// <summary>
/// Serialises every mutation of the one stored options blob, across the request scopes and the
/// background worker alike.
/// </summary>
/// <remarks>
/// Cove's store carries no row version and no concurrency check, so two writers that each load the
/// blob, change one member and save the whole thing lose one another's change with nothing
/// observable happening.
/// <para>
/// The gate is held across the load, the fold and the save, because the loss happens between a load
/// and the save built on it. Registered as a singleton: a gate per scope would be a gate per
/// request. The fold is synchronous, so no outbound request is awaited while the gate is held.
/// <para>
/// A caller that writes or reads a store beside the blob before folding it passes that step to
/// <see cref="MutateAfterAsync"/>, so the two are one serialized step rather than two that can
/// interleave with another save's.
/// </para>
/// </para>
/// </remarks>
public sealed class OptionsWriteGate(ILogger<OptionsWriteGate> logger) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ILogger _log = logger;

    /// <summary>
    /// Applies <paramref name="fold"/> to the stored options and answers what is persisted after the
    /// call.
    /// </summary>
    /// <remarks>
    /// <paramref name="fold"/> receives the options as this call loaded them rather than as an
    /// earlier reader saw them, so a mutation decided either side of a network round trip lands on
    /// the blob as it stands.
    /// <para>
    /// Nothing is written when the fold answers a value equal to the one it was given, nor when a
    /// blob is stored that the model could not bind: the value the fold ran on is then the load's
    /// defaults, and saving it would replace the stored connection, watermarks, callback host and
    /// upgrade behaviour with them. Such a call answers the loaded defaults and does not throw.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="options"/> or <paramref name="fold"/> is null.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public Task<WhisparrSyncOptions> MutateAsync(
        OptionsStore options,
        Func<WhisparrSyncOptions, WhisparrSyncOptions> fold,
        CancellationToken ct)
        => MutateAfterAsync(options, null, fold, ct);

    /// <summary>
    /// Runs <paramref name="write"/> against a store beside the options and then applies
    /// <paramref name="fold"/>, under one hold.
    /// </summary>
    /// <remarks>
    /// <paramref name="write"/> receives the options as this call loaded them, so a value it derives
    /// from the stored blob is the one the fold then lands on. It writes or reads a store this
    /// extension owns beside the options, such as the credential row a fold checks its address
    /// against, and never sends an outbound request: the gate is held while it runs, and everything
    /// else that writes the blob waits behind it.
    /// <para>
    /// The write is not undone when the fold declines to save. The two stores commit separately,
    /// which is what holding them under one gate narrows rather than removes.
    /// </para>
    /// <para>
    /// <paramref name="replaceUnreadable"/> saves over a blob the model could not bind, for the one
    /// caller that carries a person's own save. That save is the only way out of such a blob, so it
    /// is written even when it equals the defaults the fold ran on.
    /// </para>
    /// </remarks>
    public async Task<WhisparrSyncOptions> MutateAfterAsync(
        OptionsStore options,
        Func<WhisparrSyncOptions, CancellationToken, Task>? write,
        Func<WhisparrSyncOptions, WhisparrSyncOptions> fold,
        CancellationToken ct,
        bool replaceUnreadable = false)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(fold);

        // Outside the try, so a cancelled wait releases nothing it never took.
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var load = await options.LoadReportedAsync(ct).ConfigureAwait(false);
            var stored = load.Options;

            if (write is not null)
            {
                await write(stored, ct).ConfigureAwait(false);
            }

            var next = fold(stored);

            // Compared as the blob they persist as, so every member that reaches the store takes
            // part and one that does not cannot make a write vanish.
            var replacing = !load.Bound && replaceUnreadable;
            if (!replacing && string.Equals(
                    WhisparrSyncOptions.Persisted(next),
                    WhisparrSyncOptions.Persisted(stored),
                    StringComparison.Ordinal))
            {
                return stored;
            }

            if (!load.Bound && !replacing)
            {
                // Checked after the equal-value short circuit, so a fold that would have written
                // nothing anyway is not reported as a refusal.
                WhisparrSyncLog.OptionsMutationRefusedOverUnreadableBlob(_log);
                return stored;
            }

            await options.SaveAsync(next, ct).ConfigureAwait(false);
            return next;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
