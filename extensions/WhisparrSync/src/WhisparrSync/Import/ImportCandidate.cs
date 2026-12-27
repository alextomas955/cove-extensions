using WhisparrSync.Contracts;

namespace WhisparrSync.Import;

// One file an instance says it has, whichever channel reported it. Both feeders project into this
// type, so the ingest core has one input.
// No reported root: the import event carries none, so the roots are read from the instance instead.
// The reported path is the file as the reporting system spells it, and is never passed to the
// host. The two systems need not spell it the same way.
// A candidate at the right path with the wrong reported size is a different file. The remote id is
// the only signal a scene is matched on, and is null when the delivery carried none. Source is the
// metadata source that issued it, and is null where the instance did not say which source it reads;
// the remote id is then null as well, because no member of the delivery could be read as one.
internal sealed record ImportCandidate(
    MetadataSource? Source,
    string ReportedPath,
    long? ReportedSize,
    string? RemoteId)
{
    // The backstop reads the record at its mark on every pass. A refusal of it was listed the first
    // time, so one that is no longer listed was dismissed or followed by newer ones.
    public bool ReadByAnEarlierPass { get; init; }

    // The backstop reads newer history first, and Try again runs a delivery from the past, so a
    // refusal can be listed for a file newer than this one. This file's success then says nothing
    // about that one, and takes only this file off the list.
    public bool FollowsANewerRefusal { get; init; }

    // The size a history record gives. Apart from ReportedSize because it never decides which file a
    // path names: the file at the path can have been replaced since the record was written.
    public long? RecordedSize { get; init; }

    // When the instance imported the file, by its own clock.
    public DateTimeOffset? RecordedAt { get; init; }
}
