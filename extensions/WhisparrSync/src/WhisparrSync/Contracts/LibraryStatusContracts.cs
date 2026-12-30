using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

// Separate from WhisparrEntityKind, because every switch on that kind throws for one it cannot
// express, and Whisparr monitors no video.
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum LibraryCardKind
{
    Video,

    Studio,

    Performer,
}

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum LibraryStatusRefusalKind
{
    None,

    NoInstanceConnected,

    /// <summary>No whole answer arrived.</summary>
    InstanceUnreachable,

    KeyRejected,

    /// <summary>The connected Whisparr is older than the oldest version this extension works with.</summary>
    WhisparrTooOld,

    /// <summary>
    /// Whisparr is running, and its answer was another refusal or could not be read.
    /// </summary>
    InstanceRefused,
}

/// <summary>
/// Cove's own ids. The server reads the identifier Whisparr is given from the library, so a caller
/// cannot name one.
/// </summary>
public sealed record LibraryStatusRequest(IReadOnlyList<int> CoveIds);

/// <summary>
/// Whisparr's monitored flag. Exclusion is decided first, so a scene that is both excluded and not
/// held reads as excluded.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum WhisparrEntityState
{
    NotAdded,

    Monitored,

    Unmonitored,

    /// <summary>
    /// The scene is on Whisparr's exclusion list. The Missing tab reports it only for the scenes it
    /// lists under its excluded status, and leaves them out of every other list.
    /// </summary>
    Excluded,

    StatusUnknown,
}

/// <summary>
/// A studio or performer is never excluded and its <c>InLibrary</c> is always null, because
/// Whisparr answers both for a scene only.
/// </summary>
// JsonRequired says in the wire document that an answer always carries the member.
public sealed record LibraryCardReading(WhisparrEntityState State, [property: JsonRequired] bool? InLibrary = null);

/// <summary>
/// A null <c>Reading</c> is a card with nothing to look up in Whisparr. It draws no badge.
/// </summary>
public sealed record LibraryStatusRow(int CoveId, LibraryCardReading? Reading);

/// <summary>
/// One row per id answered for, in the order requested. <c>MoreNotAnswered</c> says that the
/// request named more cards than one page answers for, so the caller asks again for the ids with no
/// row.
/// </summary>
/// <remarks>
/// <c>Kind</c> repeats the route's segment so that the enum reaches the wire document and the
/// browser can import its members. <c>Source</c> is null where no metadata source was read.
/// </remarks>
public sealed record LibraryStatusView(
    LibraryCardKind Kind,
    IReadOnlyList<LibraryStatusRow> Rows,
    LibraryStatusRefusalKind Refusal,
    [property: JsonRequired] bool MoreNotAnswered = false,
    [property: JsonRequired] MetadataSource? Source = null);
