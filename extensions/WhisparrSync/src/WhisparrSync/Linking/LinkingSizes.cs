namespace WhisparrSync.Linking;

internal sealed record LinkingSizes
{
    // Also how many scenes one read of the library names.
    public int PerformersInOneRead { get; init; } = 500;

    // Whisparr starts a photo download for every performer a write makes visible, all at once and
    // on the threads its own requests need. So each performer costs more in a larger write, and one
    // the size of a list read takes longer than its time limit.
    public int PerformersInOneWrite { get; init; } = 25;

    public int AddedFilesInOnePage { get; init; } = 100;
}
