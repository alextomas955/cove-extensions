using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SyncRefusalKind
{
    None,

    NoInstanceConnected,

    /// <summary>A second run would offer the same scenes again.</summary>
    AlreadyRunning,
}

/// <param name="NotYetThere">How many identified scenes Whisparr does not hold.</param>
/// <param name="AlreadyThere">How many identified scenes it already holds.</param>
/// <param name="Skipped">
/// How many library entries carry no identifier Whisparr names entries by, so a run cannot add
/// them.
/// </param>
/// <param name="WithNoFileRecorded">
/// How many of <paramref name="AlreadyThere"/> Whisparr records no file against. A run still has
/// files to hand over for these.
/// </param>
/// <param name="Source">The metadata source the library's identifiers were read in.</param>
/// <param name="Endpoint">
/// The Remote ID endpoint of that source in Cove, so the page can list the videos that carry none.
/// </param>
public sealed record SyncPreviewView(
    int NotYetThere,
    int AlreadyThere,
    int Skipped,
    int WithNoFileRecorded,
    DateTimeOffset CountedAt,
    MetadataSource Source,
    string Endpoint);

/// <summary>
/// <c>View</c> is null where no counts are in date. <c>LastSyncedAt</c> is null where no library
/// run has finished since Whisparr's address was saved. <c>LastSyncUnfinished</c> is true where Cove
/// stopped during the last run, until another run ends. <c>RecountFailed</c> is true where the
/// count a run takes when it ends could not finish, until a count or another run starts over it.
/// </summary>
public sealed record SyncPreviewRead(
    SyncPreviewView? View,
    SyncRefusalKind Refusal,
    bool SyncRunning,
    DateTimeOffset? LastSyncedAt,
    bool LastSyncUnfinished,
    bool RecountFailed);

/// <summary>
/// <c>AlsoMonitor</c> is not stored, because a stored one would apply to a run started from
/// somewhere else. Absent reads as false.
/// </summary>
public sealed record SyncRunRequest(bool AlsoMonitor);

/// <summary>The job id is null on a refusal.</summary>
public sealed record SyncEnqueued(string? JobId, SyncRefusalKind Refusal);
