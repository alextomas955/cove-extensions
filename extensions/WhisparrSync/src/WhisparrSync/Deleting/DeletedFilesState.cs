namespace WhisparrSync.Deleting;

/// <summary>
/// Whether links to deleted files can be left that no event names any more, and whether the folders
/// were read so recently that a delete does not start another reading. Cove reports each deleted
/// video once.
/// </summary>
internal sealed class DeletedFilesState(TimeProvider clock)
{
    // A reading opens every link, and Cove's other exclusive jobs wait for it. Each rest is this many
    // times as long as the reading before it.
    private const int RestInReadings = 10;

    // After a shorter reading there is no rest. A video deleted in a rest keeps its link until a
    // scan, a sync or a later delete, and one more short reading holds up no other job for long.
    private static readonly TimeSpan ShortestToRestAfter = TimeSpan.FromSeconds(5);

    // Set at the start, because what an earlier run of Cove left is not stored.
    private bool _left = true;

    private Reading? _last;

    internal bool Left => Volatile.Read(ref _left);

    internal bool Rests
        => Volatile.Read(ref _last) is { } last
            && last.Took >= ShortestToRestAfter
            && clock.GetElapsedTime(last.EndedAt) < last.Took * RestInReadings;

    internal void Leave() => Volatile.Write(ref _left, true);

    // Called before a run reads the folders, so a video deleted during the run is not lost.
    internal void Take() => Volatile.Write(ref _left, false);

    internal void FoldersRead(TimeSpan took)
        => Volatile.Write(ref _last, new Reading(clock.GetTimestamp(), took));

    private sealed record Reading(long EndedAt, TimeSpan Took);
}
