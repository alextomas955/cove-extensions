namespace WhisparrSync.ChangedIds;

/// <summary>
/// Whether videos can be left whose file is still with an old scene in Whisparr. Cove reports a changed
/// video once.
/// </summary>
internal sealed class ChangedIdsState
{
    // Both are set at the start, because what an earlier run of Cove left is not stored.
    private bool _left = true;

    private bool _waitsForWhisparr = true;

    /// <summary>For the next scan.</summary>
    internal bool Left => Volatile.Read(ref _left);

    /// <summary>For the worker too, which tries again once Whisparr answers and the setup is ready.</summary>
    internal bool WaitsForWhisparr => Volatile.Read(ref _waitsForWhisparr);

    internal void Leave() => Volatile.Write(ref _left, true);

    internal void WaitForWhisparr()
    {
        Volatile.Write(ref _waitsForWhisparr, true);
        Leave();
    }

    // Called before the library is read, so that a video changed meanwhile is not lost.
    internal void Take()
    {
        Volatile.Write(ref _waitsForWhisparr, false);
        Volatile.Write(ref _left, false);
    }
}
