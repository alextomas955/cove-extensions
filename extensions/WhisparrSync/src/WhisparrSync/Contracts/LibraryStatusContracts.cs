using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Contracts;

/// <summary>Which kind of library card a status read is about.</summary>
/// <remarks>
/// Held apart from <see cref="WhisparrEntityKind"/> and never folded into it. Every arm switching on
/// that kind throws for one it cannot express, and a video is not an entity this product monitors,
/// so a member added there would reach a throw rather than an answer.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum LibraryCardKind
{
    /// <summary>A scene card in a videos view.</summary>
    Video,

    Studio,

    Performer,
}

/// <summary>Why a whole page of cards cannot be answered for, or that it can.</summary>
/// <remarks>Stated once for the page rather than once per card.</remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum LibraryStatusRefusalKind
{
    /// <summary>Nothing was refused.</summary>
    None,

    /// <summary>No instance is configured, so no status could be read.</summary>
    NoInstanceConnected,

    /// <summary>
    /// The instance was asked and no whole answer arrived, or it failed while it answered.
    /// </summary>
    InstanceUnreachable,

    /// <summary>The instance answered that it does not accept the stored key.</summary>
    KeyRejected,

    /// <summary>The instance answered, and its answer was another refusal or could not be read.</summary>
    /// <remarks>
    /// Distinct from <see cref="InstanceUnreachable"/> because the instance is running, so a reader
    /// told to start it would look in the wrong place.
    /// </remarks>
    InstanceRefused,
}

/// <summary>Which cards one status read is about.</summary>
/// <remarks>
/// The identifiers are Cove's own, bounded by what one rendered page carries. Which identifier the
/// connected instance is given is re-resolved on the server from the library's own identity row, so
/// a caller naming a third party's identifier is not expressible here.
/// </remarks>
public sealed record LibraryStatusRequest(IReadOnlyList<int> CoveIds);

/// <summary>What the connected instance holds for one entity, on the one axis every view draws.</summary>
/// <remarks>
/// The axis is the instance's monitored flag. Holding a file is not on it, and is carried beside it
/// where a surface reports one. Exclusion is decided first, so a scene that is both excluded and
/// unheld is excluded.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum WhisparrEntityState
{
    /// <summary>The instance holds no entry for the entity.</summary>
    NotAdded,

    /// <summary>The instance holds the entity and monitors it.</summary>
    Monitored,

    /// <summary>The instance holds the entity and does not monitor it.</summary>
    Unmonitored,

    /// <summary>The instance's user has put the scene on its exclusion list.</summary>
    /// <remarks>
    /// A scene's row does not say so, and an excluded scene is left out of the Missing tab, so only a
    /// library card and the scene tab report it.
    /// </remarks>
    Excluded,

    /// <summary>No state could be established, so nothing about the instance is claimed.</summary>
    StatusUnknown,
}

/// <summary>What the connected instance holds for one card.</summary>
/// <param name="State">
/// The card's state. Never excluded on the studio and performer path: the exclusion list this
/// extension reads names scenes only.
/// </param>
/// <param name="InLibrary">
/// Whether the instance holds a file for it, or null where nothing was established. Always null on
/// the studio and performer path: a file is a fact about one scene, and no answer on that path
/// carries one.
/// </param>
// JsonRequired says in the wire document that an answer always carries the member.
public sealed record LibraryCardReading(WhisparrEntityState State, [property: JsonRequired] bool? InLibrary = null);

/// <summary>One requested card's answer.</summary>
/// <remarks>
/// A null <c>Reading</c> is a card this extension cannot speak for at all. It draws no badge; it is
/// not a state and never reads as one.
/// </remarks>
public sealed record LibraryStatusRow(int CoveId, LibraryCardReading? Reading);

/// <summary>What one page of cards holds, as the badges read it.</summary>
/// <remarks>
/// One row per identifier answered for, in the order requested, so the row count is bounded by the
/// route's own page and never grows with the library. <c>MoreNotAnswered</c> says the request named
/// more cards than one page answers for; the cards with no row here are the ones to ask about
/// again, so a caller needs no figure of its own to reach every card.
/// <para>
/// The kind is carried because the route names it in a path segment, where no generated type can
/// reach it. Answered here it reaches the wire document as an enum, so the browser imports the
/// members instead of transcribing them.
/// </para>
/// <para>
/// <c>Source</c> is the metadata source the cards were looked up in, so the page can name the link a
/// card with no reading lacks. It is null where no source was read.
/// </para>
/// </remarks>
public sealed record LibraryStatusView(
    LibraryCardKind Kind,
    IReadOnlyList<LibraryStatusRow> Rows,
    LibraryStatusRefusalKind Refusal,
    [property: JsonRequired] bool MoreNotAnswered = false,
    [property: JsonRequired] MetadataSource? Source = null);
