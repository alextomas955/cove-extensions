using System.Diagnostics;
using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Contracts;

/// <summary>Why nothing was done for a studio, a performer or a scene, or that nothing was refused.</summary>
/// <remarks>
/// One value per reason, never collapsed into a generic failure: each sends the user somewhere
/// different, and several are indistinguishable under the wrong test.
/// <para>
/// The backend answers with a kind, and the sentence a user reads is a frontend constant, so nothing
/// an instance said can reach the copy. That matters more here than elsewhere: the instance can
/// answer a refused add with a body carrying a full stack trace.
/// </para>
/// <para>In the member names an entity is a studio, a performer or a scene.</para>
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum RefusalKind
{
    /// <summary>Nothing was refused.</summary>
    None,

    /// <summary>No instance is configured, so no request was made.</summary>
    NotConfigured,

    /// <summary>
    /// The account that asked holds no read over this entity, so nothing was sent for it.
    /// </summary>
    /// <remarks>
    /// Decided against the caller rather than against the elevated principal the run's per-entity
    /// work uses, and read rather than write: an entity a scoped account cannot see is one it cannot
    /// name here either.
    /// </remarks>
    CallerMayNotReachThisEntity,

    /// <summary>
    /// The entity carries no identifier in the connected instance's own namespace, so there is
    /// nothing to name it by.
    /// </summary>
    /// <remarks>
    /// One kind whether the library holds no link at all or holds one only in another source's
    /// namespace. The namespace that counts is whichever the connected instance identifies entities
    /// in, and the answer carrying this kind names it.
    /// </remarks>
    NoIdentityInThisNamespace,

    /// <summary>
    /// The entity carries several different identifiers in the connected instance's namespace, so
    /// which one names it is undecided.
    /// </summary>
    /// <remarks>
    /// A refusal rather than a first-row pick. The rows are matched by the host's own same-source
    /// rule, which treats two spellings of one provider as one source, so an entity can hold two
    /// matching rows carrying two different identifiers. Taking whichever came first would aim this
    /// extension's stored credential at whichever entity the row order happened to name.
    /// </remarks>
    SeveralIdentitiesInThisNamespace,

    /// <summary>The instance offers no quality profile, so no add can be composed.</summary>
    /// <remarks>
    /// A stop taken before anything is sent. A profile id of zero would leave the entity monitored
    /// with nothing it can acquire under.
    /// </remarks>
    NoQualityProfile,

    /// <summary>The instance offers no library root, so no add can be composed.</summary>
    /// <remarks>
    /// A stop taken before anything is sent. A fresh instance is exactly this case, and its add
    /// answers a conflict carrying a full stack trace.
    /// </remarks>
    NoRootFolder,

    /// <summary>
    /// The library root this entity's own files sit under is one the instance has agreed no spelling
    /// for, so no add can be composed for it.
    /// </summary>
    /// <remarks>
    /// Distinct from <see cref="NoRootFolder"/>, which is the instance offering no root at all. Here
    /// the instance offers one, and what is not known is where the instance sees the library root. A
    /// person states that in the settings of this extension, not in Whisparr.
    /// </remarks>
    NoAgreedRootForThisEntity,

    /// <summary>
    /// The library root this entity's own files sit under has an agreed spelling, and the instance
    /// has no root folder inside it or around it, so no add can be composed for it.
    /// </summary>
    /// <remarks>
    /// Distinct from <see cref="NoAgreedRootForThisEntity"/> because the path is known and stating it
    /// changes nothing: what is missing is a root folder in the instance.
    /// </remarks>
    NoRootFolderInThisLibraryPath,

    /// <summary>
    /// The quality profile the settings choose is no longer in the instance, so nothing is added.
    /// </summary>
    /// <remarks>Another profile is never taken in its place: it can download the wrong quality.</remarks>
    ChosenQualityProfileGone,

    /// <summary>The instance was asked and no whole answer arrived.</summary>
    /// <remarks>
    /// Distinct from <see cref="InstanceRefused"/> because the instance declined nothing: it is down
    /// or the address does not reach it, so the reader is sent to the instance rather than to the
    /// entity.
    /// </remarks>
    DidNotReachWhisparr,

    /// <summary>The instance answered, and would not do it.</summary>
    InstanceRefused,

    /// <summary>The instance answered, and the answer was larger than this product will read.</summary>
    /// <remarks>
    /// Distinct from <see cref="InstanceRefused"/> because the limit is this product's own, so a
    /// reader sent to look at the instance would find it answering correctly.
    /// </remarks>
    AnswerTooLargeToRead,

    /// <summary>The instance answered, and named no metadata source this product reads.</summary>
    /// <remarks>
    /// Distinct from <see cref="InstanceRefused"/> because the instance declined nothing, so its log
    /// holds no reason.
    /// </remarks>
    MetadataSourceNotRead,

    /// <summary>The instance answered, and does not hold the studio or performer.</summary>
    /// <remarks>
    /// Distinct from <see cref="InstanceRefused"/> because the instance declined nothing: it reported
    /// an absence. Only a read taken before anything was sent can state it; a read taken after an
    /// accepted write reports the change not arriving rather than an absence.
    /// </remarks>
    InstanceHoldsNoSuchEntity,

    /// <summary>The change was accepted, and the read taken straight after it does not report it.</summary>
    /// <remarks>
    /// Its own kind because it is the one refusal reached only after a write left. Every other kind
    /// can say nothing was changed; this one cannot. What the instance now holds is unknown here
    /// rather than unchanged, whether the read found no entity, found one it does not monitor, or
    /// could not be classified at all.
    /// </remarks>
    InstanceDidNotReportTheChange,

    /// <summary>The instance holds no entry for the scene, so there was nothing to act on.</summary>
    /// <remarks>
    /// A legitimate answer rather than a failure: the instance reported an absence instead of
    /// declining, which sends a reader somewhere different from every other value here.
    /// </remarks>
    WhisparrHasNoEntryForScene,

    /// <summary>The instance already holds an entry for the scene, so an add would add nothing.</summary>
    /// <remarks>
    /// Read off the instance's own row before the add is composed, so a second entry is never
    /// created. Not a failure: the state the reader wanted is the state the instance is already in.
    /// </remarks>
    WhisparrAlreadyHoldsThisScene,

    /// <summary>The instance holds the scene and is not looking for it, so nothing was sent.</summary>
    /// <remarks>
    /// Answered only within a selection's search, which covers the scenes the instance monitors so
    /// that its cost outside Cove stays bounded. A search on one scene is sent whatever its flag.
    /// Held apart from an absent entry.
    /// </remarks>
    WhisparrIsNotMonitoringThisScene,

    /// <summary>The scene is on the instance's exclusion list, so nothing was sent.</summary>
    /// <remarks>
    /// Answered for an add, a monitor and a search. The instance itself would act on all three, so
    /// the exclusion holds only because Cove refuses them.
    /// </remarks>
    SceneIsExcluded,

    /// <summary>The scene is not on the instance's exclusion list, so nothing was sent.</summary>
    /// <remarks>
    /// Answered for a remove exclusion. Not a failure: the scene is already in the state the reader
    /// asked for.
    /// </remarks>
    SceneIsNotExcluded,

    /// <summary>
    /// The scene is already on the instance's exclusion list and not monitored, so nothing was sent.
    /// </summary>
    /// <remarks>
    /// Answered for an exclude. Not a failure: the scene is already in the state the reader asked
    /// for. Held apart from <see cref="SceneIsExcluded"/>, which refuses a verb the exclusion stops.
    /// </remarks>
    SceneIsAlreadyExcluded,

    /// <summary>
    /// The instance already monitors the scene, or already does not, so nothing was sent.
    /// </summary>
    /// <remarks>
    /// Answered for a monitor and an unmonitor. Not a failure: the scene is already in the state the
    /// reader asked for.
    /// </remarks>
    SceneIsAlreadyInThatState,
}

/// <summary>Why something was not done, and what the reason names.</summary>
/// <remarks>
/// An answer whose refusal can name nothing carries the <see cref="RefusalKind"/> alone.
/// </remarks>
/// <param name="Kind">The reason.</param>
/// <param name="GoneQualityProfile">
/// The name of the chosen quality profile that the instance no longer has. Null beside every other
/// kind.
/// </param>
/// <param name="LibraryPath">
/// The library path, as the instance sees it, that has no root folder of the instance in it. Null
/// beside every other kind.
/// </param>
// JsonRequired says in the wire document that an answer always carries the member.
public readonly record struct Refusal(
    [property: JsonRequired] RefusalKind Kind,
    [property: JsonRequired] string? GoneQualityProfile = null,
    [property: JsonRequired] string? LibraryPath = null)
{
    /// <summary>A refusal that names nothing.</summary>
    public static implicit operator Refusal(RefusalKind kind) => new(kind);

    // Why a read gave nothing to act on. None where a whole answer arrived, also one that could not be
    // read: what is missing from it is for the reader of it to say.
    internal static RefusalKind OfRead(WhisparrAnswer answer)
        => answer.Outcome switch
        {
            WhisparrOutcome.Accepted or WhisparrOutcome.Unreadable => RefusalKind.None,
            WhisparrOutcome.TooLarge => RefusalKind.AnswerTooLargeToRead,
            WhisparrOutcome.NoAnswer => RefusalKind.DidNotReachWhisparr,
            WhisparrOutcome.Refused or WhisparrOutcome.KeyRejected or WhisparrOutcome.Failed
                => RefusalKind.InstanceRefused,
            _ => throw new UnreachableException(),
        };

    // Why a write changed nothing, or None where the instance took it.
    internal static RefusalKind OfWrite(WhisparrAnswer answer)
        => answer.Taken ? RefusalKind.None : OfRead(answer);
}
