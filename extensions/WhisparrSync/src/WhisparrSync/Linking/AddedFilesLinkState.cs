namespace WhisparrSync.Linking;

/// <summary>What the run over the added files shares with the events that start one.</summary>
internal sealed class AddedFilesLinkState
{
    private volatile int _readsThrough;

    // Whether a scan asked for the next run. A run an update enqueued counts as the scan's where the
    // scan found it still waiting to start.
    private bool _afterScan;

    /// <summary>The last of Cove's identifier rows the run going now reads, 0 while none goes.</summary>
    internal int ReadsThrough
    {
        get => _readsThrough;
        set => _readsThrough = value;
    }

    internal void ScanAsked() => Volatile.Write(ref _afterScan, true);

    internal bool TakeScanAsked() => Interlocked.Exchange(ref _afterScan, false);
}
