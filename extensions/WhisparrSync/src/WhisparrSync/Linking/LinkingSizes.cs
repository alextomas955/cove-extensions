namespace WhisparrSync.Linking;

/// <summary>How much one read or one write of a linking run carries.</summary>
internal sealed record LinkingSizes
{
    // How many performers one list read carries, and how many scenes one read of the library names.
    public int PerformersInOneRead { get; init; } = 500;

    // How many performers one editor write and one refresh carry. Whisparr starts a photo download for
    // every performer a write makes visible, all at once and on the threads its own requests need, so
    // each performer costs more in a larger write and one the size of a list read outlives its limit.
    public int PerformersInOneWrite { get; init; } = 25;

    public int AddedFilesInOnePage { get; init; } = 100;
}
