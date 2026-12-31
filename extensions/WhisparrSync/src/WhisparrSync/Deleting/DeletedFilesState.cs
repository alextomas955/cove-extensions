namespace WhisparrSync.Deleting;

/// <summary>
/// Whether a deleted video can be left that no event names any more. Cove reports each deleted video once.
/// </summary>
internal sealed class DeletedFilesState
{
    // Set at the start, because what an earlier run of Cove left is not stored.
    private bool _left = true;

    internal bool Left => Volatile.Read(ref _left);

    internal void Leave() => Volatile.Write(ref _left, true);

    // Called before a run reads what was deleted, so a video deleted during the run is not lost.
    internal void Take() => Volatile.Write(ref _left, false);
}
