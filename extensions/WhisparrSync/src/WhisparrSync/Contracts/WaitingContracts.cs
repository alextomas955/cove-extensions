namespace WhisparrSync.Contracts;

/// <summary>
/// What waits for the user. <c>Downloads</c> is how many finished downloads Whisparr does not import by
/// itself, and null where its queue was not read. Zero does not say that none waits, because Whisparr leaves
/// out the downloads of a client it cannot reach. <c>Files</c> is how many files that Cove did not import are
/// listed. <c>HasUnlistedFiles</c> says that there are more, which nothing counts exactly.
/// </summary>
public sealed record WaitingCount(int? Downloads, int Files, bool HasUnlistedFiles);
