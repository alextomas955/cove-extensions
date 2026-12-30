using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using WhisparrSync.Options;

namespace WhisparrSync.Contracts;

/// <summary>
/// Deliberately coarse. The caller is anonymous, so an answer that varied with what is on disk
/// would let it probe the file system.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ImportEventOutcome
{
    /// <summary>
    /// The delivery named an event this extension acts on. It does not say that a file was
    /// imported.
    /// </summary>
    Accepted,

    Ignored,
}

public sealed record ImportAcknowledgement(ImportEventOutcome Outcome);

// Stored in the options blob. Renaming a member makes the whole stored blob load as defaults, and
// the extension then refuses every write until the blob is repaired. The converter is declared on
// the type, because one on a serializer options object would override it.
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ImportRefusalCause
{
    NotFoundUnderAnyRoot,

    /// <summary>Two or more candidates verified, so none was chosen.</summary>
    AmbiguousCandidates,

    /// <summary>Cove was asked to take the verified file and would not.</summary>
    Unreadable,

    /// <summary>
    /// The file arrived in the folder this extension keeps for the entity and could not be given a
    /// name in the library.
    /// </summary>
    NotPlacedInLibrary,

    /// <summary>The reported path is under none of the root folders Whisparr declares.</summary>
    OutsideWhisparrRootFolders,

    NoWhisparrRootFolders,

    WhisparrRootFoldersNotRead,

    NoLibraryFolders,

    /// <summary>More than one library item carries the identifier the delivery named.</summary>
    AmbiguousIdentity,

    /// <summary>
    /// The library holds the file with no item, and no item carries an identifier the delivery
    /// named.
    /// </summary>
    HeldWithoutScene,

    /// <summary>
    /// The library holds the file on one item, and another item carries the identifier the delivery
    /// named.
    /// </summary>
    HeldByAnotherVideo,
}

/// <summary>
/// The import can run again only for a delivery that was kept. One with a path or an identifier
/// that is too long is not kept. <c>HasSceneId</c> says that the delivery named the scene or the movie of
/// the file, so another try can find out what it is.
/// </summary>
public sealed record ImportBannerPathLine(
    string Path, ImportRefusalCause Cause, bool CanRetry, bool HasSceneId);

/// <summary>
/// <c>Root</c> and <c>Path</c> are spelled as the banner lists them. <c>Root</c> is blank for the
/// line that no root is at fault for.
/// </summary>
public sealed record ImportRetryRequest(string Root, string Path);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ImportRetryOutcome
{
    InLibrary,

    /// <summary>The import refused the file again. The banner names the cause.</summary>
    Refused,

    /// <summary>The banner lists no such path, or lists it with no delivery to run again.</summary>
    NotRetryable,

    /// <summary>
    /// Cove has no metadata server for the source the delivery names. Nothing was run and the path
    /// stays listed.
    /// </summary>
    Held,
}

/// <summary><c>Banner</c> is read after the run.</summary>
public sealed record ImportRetryResult(ImportRetryOutcome Outcome, ImportBannerView Banner);

/// <summary>
/// <c>Root</c> is spelled as Whisparr spells it, and is blank for the refusals no root is at fault
/// for. The paths are newest first, at most <see cref="ImportRootRefusals.NewestPathsKept"/> of
/// them.
/// </summary>
public sealed record ImportBannerRootLine(
    string Root,
    int CountSinceLastSuccess,
    IReadOnlyList<ImportBannerPathLine> NewestPaths);

/// <summary>
/// What Whisparr reported and Cove's library does not hold. The contained count is of the records
/// the backstop could not take: it never offers them again, so only a dismiss clears the count.
/// </summary>
public sealed record ImportBannerView(
    IReadOnlyList<ImportBannerRootLine> Roots,
    int RecordsContained)
{
    internal static ImportBannerView From(
        IReadOnlyList<ImportRootRefusals> refusals, int recordsContained)
        => new(
            [
                .. refusals.Select(entry => new ImportBannerRootLine(
                    entry.Root,
                    entry.CountSinceLastSuccess,
                    [.. entry.NewestPaths.Select(path => new ImportBannerPathLine(
                        path.Path,
                        path.Cause,
                        CanRetry: path.Delivery is not null,
                        HasSceneId: !string.IsNullOrWhiteSpace(
                            path.Delivery?.MovieId ?? path.Delivery?.RemoteId)))])),
            ],
            recordsContained);
}
