using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using WhisparrSync.Options;

namespace WhisparrSync.Contracts;

/// <summary>What the inbound callback did with one delivery, as the delivery is told.</summary>
/// <remarks>
/// Two values, and deliberately coarse. Whether a file was found, which candidate verified, and
/// whether anything reached the library are all withheld: the caller is anonymous, and an answer
/// that varied with what is on disk would turn this route into a filesystem probe.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ImportEventOutcome
{
    /// <summary>
    /// The delivery named an event this product acts on, and it was acted on. It does not say a file
    /// was imported.
    /// </summary>
    Accepted,

    /// <summary>The delivery named an event this product does not act on, and nothing was done.</summary>
    Ignored,
}

/// <summary>What the inbound callback answers a delivery it authenticated with.</summary>
/// <remarks>
/// Neither member varies with the contents of the filesystem.
/// </remarks>
public sealed record ImportAcknowledgement(
    CallbackSecretPosition SecretPosition,
    ImportEventOutcome Outcome);

/// <summary>Why a reported file was not imported.</summary>
/// <remarks>
/// The wire spelling is declared on the type. An equivalent converter in a serializer options
/// collection would outrank it rather than duplicate it.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ImportRefusalCause
{
    /// <summary>The reported file was found under no Cove library root.</summary>
    NotFoundUnderAnyRoot,

    /// <summary>Two or more candidates verified, so none was chosen.</summary>
    AmbiguousCandidates,

    /// <summary>The host was asked to take the verified file and would not.</summary>
    /// <remarks>
    /// This spelling is persisted in the stored options blob, so it must not change: a value a
    /// later model cannot bind makes the whole blob load as defaults, and the extension runs on
    /// them, refusing every write, until the stored blob is repaired. A member is added here; none
    /// is renamed.
    /// </remarks>
    Unreadable,

    /// <summary>
    /// The downloaded file arrived in the folder this extension keeps for the entity and could not
    /// be given a name in the library.
    /// </summary>
    NotPlacedInLibrary,

    /// <summary>The reported path lies under none of the root folders the instance declares.</summary>
    OutsideWhisparrRootFolders,

    /// <summary>The instance could not be asked for its root folders, or declares none.</summary>
    NoWhisparrRootFolders,

    /// <summary>Cove declares no library folder to look under.</summary>
    NoLibraryFolders,

    /// <summary>Cove's own import could not be reached from this extension.</summary>
    ImportUnavailable,

    /// <summary>More than one library item carries the identifier the delivery named.</summary>
    AmbiguousIdentity,

    /// <summary>
    /// The library holds the file with no item, and no item carries an identifier the delivery
    /// named, either because it named none or because none matches.
    /// </summary>
    HeldWithoutScene,

    /// <summary>
    /// The library holds the file on one item, and another item carries the identifier the delivery
    /// named.
    /// </summary>
    HeldByAnotherVideo,
}

/// <summary>One offending path, and why it was not imported.</summary>
/// <remarks>
/// The cause is named per path rather than per root, so a misconfigured root and one unreadable
/// file do not read identically. Whether the import can run again is false for a path recorded
/// before its delivery was kept. The scene ID is the one the kept delivery named, so it is false for
/// such a path too.
/// </remarks>
public sealed record ImportBannerPathLine(
    string Path, ImportRefusalCause Cause, bool CanRetry, bool HasSceneId);

/// <summary>Names one listed path to run the import for again.</summary>
/// <remarks>
/// The root is the line's root as the banner spells it, blank for the line no root is at fault
/// for. The path is spelled as the banner lists it.
/// </remarks>
public sealed record ImportRetryRequest(string Root, string Path);

/// <summary>What running the import again for one listed path did.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ImportRetryOutcome
{
    /// <summary>The file is in the library now, imported or found already there.</summary>
    InLibrary,

    /// <summary>The import refused the file again. The banner names the cause.</summary>
    Refused,

    /// <summary>
    /// The banner lists no such path, or lists it with no delivery to run again. Nothing was run.
    /// </summary>
    NotRetryable,

    /// <summary>
    /// Cove has no metadata server for the source the delivery names, so the import is on hold.
    /// Nothing was run and the path stays listed.
    /// </summary>
    Held,
}

/// <summary>What running the import again did, and the banner as it reads afterwards.</summary>
public sealed record ImportRetryResult(ImportRetryOutcome Outcome, ImportBannerView Banner);

/// <summary>One Whisparr root's outstanding refusals, as the settings page reads them.</summary>
/// <remarks>
/// The root is spelled as the reporting instance spells it, and is blank for the line that holds
/// every refusal no Whisparr root is at fault for. The count is the stored one. The
/// paths are newest first, at most <see cref="ImportRootRefusals.NewestPathsKept"/> of them.
/// </remarks>
public sealed record ImportBannerRootLine(
    string Root,
    int CountSinceLastSuccess,
    IReadOnlyList<ImportBannerPathLine> NewestPaths);

/// <summary>
/// What Whisparr reported and Cove's library does not hold: the refusals outstanding, one line per
/// Whisparr root that has any, and the records the backstop could not take at all.
/// </summary>
/// <remarks>
/// A projection of the stored aggregates, never a live options type. Its size is the Whisparr root
/// count times <see cref="ImportRootRefusals.NewestPathsKept"/> plus one scalar, which is a
/// property of what is stored rather than of a truncation applied here. Roots come in the order
/// they are stored.
/// <para>
/// The contained count is a running total over every pass: the mark moved past each of those
/// records, so this channel never offers them again and only a dismiss clears the count.
/// </para>
/// </remarks>
public sealed record ImportBannerView(
    IReadOnlyList<ImportBannerRootLine> Roots,
    int RecordsContained)
{
    /// <summary>What the stored refusals and import health read as.</summary>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="refusals"/> or <paramref name="health"/> is null.
    /// </exception>
    public static ImportBannerView From(
        IReadOnlyList<ImportRootRefusals> refusals, ImportHealthAggregate health)
    {
        ArgumentNullException.ThrowIfNull(refusals);
        ArgumentNullException.ThrowIfNull(health);

        return new ImportBannerView(
            [
                .. refusals.Select(entry => new ImportBannerRootLine(
                    entry.Root,
                    entry.CountSinceLastSuccess,
                    [.. entry.NewestPaths.Select(path => new ImportBannerPathLine(
                        path.Path,
                        path.Cause,
                        CanRetry: path.Delivery is not null,
                        HasSceneId: !string.IsNullOrWhiteSpace(path.Delivery?.RemoteId)))])),
            ],
            health.RecordsContained);
    }
}
