using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using WhisparrSync.Options;

namespace WhisparrSync.Contracts;

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum FolderMappingSaveOutcome
{
    /// <summary>Stored only after a probe found the root under the supplied path.</summary>
    Stored,

    Removed,

    /// <summary>
    /// A probe did not find the root under the supplied path, so nothing was stored.
    /// </summary>
    Refused,

    /// <summary>The path is none of Cove's library paths.</summary>
    NotALibraryRoot,

    NotConfigured,
}

/// <summary>
/// <c>CoveRoot</c> has to be one of Cove's library paths, except to remove a mapping. A blank
/// <c>InstancePath</c> removes the stored mapping.
/// </summary>
public sealed record FolderMappingSaveRequest(string CoveRoot, string InstancePath);

public sealed record FolderMappingSaveResult(
    FolderMappingSaveOutcome Outcome,
    FolderAgreementRefusal? Refusal);

// Stored in the options blob and served to the settings page. The converter is declared on the
// type, because one on a serializer options object would override it.
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum FolderAgreementRefusal
{
    InstanceDeclaresNoRoot,

    /// <summary>The library holds no file under this root to look for in Whisparr.</summary>
    NoFileToProbeWith,

    /// <summary>
    /// Neither Cove nor Whisparr has the file that the library holds under this root, so nothing says
    /// where the root is. Its drive can be away.
    /// </summary>
    NoFileOnDisk,

    /// <summary>No candidate held a file of the size the library holds.</summary>
    NothingResolved,

    MoreThanOneResolved,

    /// <summary>
    /// Whisparr's answer could not be read, so this does not say that the root is absent.
    /// </summary>
    ProbeCouldNotBeRead,

    /// <summary>The folder is under none of Cove's library paths.</summary>
    FolderUnderNoLibraryRoot,
}

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum LibraryPathState
{
    Found,

    /// <summary>
    /// Whisparr has the folder under no path Cove knows, and nothing has needed it to. The user has
    /// nothing to correct, because Cove can hold folders that Whisparr does not use.
    /// </summary>
    NotFoundInWhisparr,

    /// <summary>
    /// Cove holds no scanned video in the folder to look for, and nothing has needed its path.
    /// </summary>
    NoScannedVideo,

    /// <summary>
    /// Cove holds no scanned video in the folder, and a check or a run needed its path or the user
    /// entered one. No entered path can be checked until Cove holds a video there.
    /// </summary>
    NeedsScannedVideo,

    /// <summary>
    /// The library holds videos in the folder, and the newest of them are not on disk as they were scanned.
    /// </summary>
    NotOnDisk,

    /// <summary>
    /// The user has to enter the path. A check or a run needed one, the entered one no longer
    /// works, or more than one path fits.
    /// </summary>
    NeedsPath,

    /// <summary>Whisparr could not be asked, or its answer could not be read.</summary>
    NotRead,

    /// <summary>
    /// A path is stored for a folder that is no longer one of Cove's library paths.
    /// </summary>
    NoLongerALibraryPath,
}

/// <summary>
/// <c>InstancePath</c> is the path in force, and null except where <c>State</c> is <see
/// cref="LibraryPathState.Found"/>. <c>Mapping</c> is the path the user entered, and null where
/// Cove works the path out. It stays beside a <c>Refusal</c>, because every read asks Whisparr
/// again.
/// </summary>
/// <remarks>
/// <c>PathsTried</c> holds at most <see cref="OutboundRootRefusal.PathsTriedKept"/> paths.
/// </remarks>
public sealed record FolderAgreementRootLine(
    string Root,
    LibraryPathState State,
    string? InstancePath,
    string? Mapping,
    FolderAgreementRefusal? Refusal,
    IReadOnlyList<string> PathsTried);

/// <summary>
/// One line for each of Cove's library paths, in Cove's order, then one for each stored path whose
/// folder is no longer one of them.
/// </summary>
public sealed record FolderAgreementView(IReadOnlyList<FolderAgreementRootLine> Roots);
