using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Import;

// One file Whisparr says it has, from either channel. The reported path is as Whisparr spells it,
// and is never passed to Cove. A file at the right path with another size is a different file. A
// scene is matched only on the remote id, and Source is the metadata source that issued it. Both
// are null where Whisparr did not say which source it reads.
internal sealed record ImportCandidate(
    MetadataSource? Source,
    string ReportedPath,
    long? ReportedSize,
    string? RemoteId)
{
    // Set for a movie, whose RemoteId is null. A movie's id names no scene.
    public WhisparrMovie? Movie { get; init; }

    // Which Whisparr gave the movie its InstanceId.
    public string? Instance { get; init; }

    // The backstop reads the record at its mark on every pass. A refusal of it was listed the first
    // time, so one that is no longer listed was dismissed or pushed off by newer ones.
    public bool ReadByAnEarlierPass { get; init; }

    // The backstop reads newer history first, and Try again runs an old delivery, so a refusal can
    // be listed for a newer file. This file's success then takes only this file off the list.
    public bool FollowsANewerRefusal { get; init; }

    // Whisparr took the file where it was, and downloaded nothing. Cove gives it the library's own files so.
    public bool IsInPlace { get; init; }

    // From a history record. Never decides which file a path names, because the file can have been
    // replaced since.
    public long? RecordedSize { get; init; }

    // By Whisparr's own clock.
    public DateTimeOffset? RecordedAt { get; init; }
}
