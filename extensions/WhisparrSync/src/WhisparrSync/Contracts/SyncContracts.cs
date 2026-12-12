using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using WhisparrSync.Identity;

namespace WhisparrSync.Contracts;

/// <summary>Why the sync surface cannot answer or cannot act, or that it can.</summary>
/// <remarks>
/// The backend answers with a kind, and the sentence a user reads is a frontend constant, so
/// nothing an instance said can reach the copy.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SyncRefusalKind
{
    /// <summary>Nothing was refused.</summary>
    None,

    /// <summary>No instance is configured, so nothing could be counted.</summary>
    NoInstanceConnected,

    /// <summary>A run is already in flight, and a second one would offer the same scenes again.</summary>
    AlreadyRunning,
}

/// <summary>What one count found, and when it found it.</summary>
/// <param name="NotYetThere">How many identified scenes the instance does not hold.</param>
/// <param name="AlreadyThere">How many identified scenes it already holds.</param>
/// <param name="Skipped">
/// How many of the library's own entries this count can offer for nothing: they carry no identifier
/// the instance names entries by, so a run could compose no add for them.
/// </param>
/// <param name="WithNoFileRecorded">
/// How many of the entries the instance already holds it records no file against. A subset of
/// <paramref name="AlreadyThere"/>, and the figure that says a run still has files to hand over
/// where there is nothing left to register.
/// </param>
/// <param name="CountedAt">When the count was taken, so the page can state its age.</param>
/// <param name="Source">
/// The metadata source the library's identifiers were read in, so the page can name the link a
/// skipped scene is missing.
/// </param>
/// <param name="Endpoint">
/// The Remote ID endpoint that source is read under in Cove, so the page can list the videos that
/// carry no Remote ID there.
/// </param>
public sealed record SyncPreviewView(
    int NotYetThere,
    int AlreadyThere,
    int Skipped,
    int WithNoFileRecorded,
    DateTimeOffset CountedAt,
    MetadataSource Source,
    string Endpoint);

/// <summary>One read of the count slot, and whether a run is in flight behind it.</summary>
/// <remarks>
/// The counts ride one member, so a read cannot answer some of them. A view missing one number
/// would render as a zero, which is a confident report this product cannot support. <c>View</c> is
/// null where no counts are in date. <c>LastSyncedAt</c> is when a library run last finished against
/// the connected instance, and null where none has since its address was saved.
/// <c>RecountFailed</c> is true where the count a library run takes when it ends could not finish,
/// until a count or another run starts over it.
/// </remarks>
public sealed record SyncPreviewRead(
    SyncPreviewView? View,
    SyncRefusalKind Refusal,
    bool SyncRunning,
    DateTimeOffset? LastSyncedAt,
    bool RecountFailed);

/// <summary>What one library run was asked to do.</summary>
/// <remarks>
/// The monitor choice travels with the press rather than being stored: it is the reader's decision
/// about this run, and a stored one would apply to a run started from somewhere else.
/// </remarks>
/// <param name="AlsoMonitor">
/// Whether the scenes the run offers should also be marked wanted. Absent reads as false, so a
/// caller that names nothing monitors nothing.
/// </param>
public sealed record SyncRunRequest(bool AlsoMonitor);

/// <summary>The job id a sync enqueue answered with, or why it answered none.</summary>
/// <remarks>The job id is null on a refusal.</remarks>
public sealed record SyncEnqueued(string? JobId, SyncRefusalKind Refusal);
