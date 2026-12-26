using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using WhisparrSync.Options;

namespace WhisparrSync.Contracts;

/// <summary>What a save of one library root's mapping came to.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum FolderMappingSaveOutcome
{
    /// <summary>
    /// The mapping is stored. Answered only where a probe run with the supplied path resolved the
    /// root under it.
    /// </summary>
    Stored,

    /// <summary>The stored mapping for that root was removed.</summary>
    Removed,

    /// <summary>
    /// A probe ran with the supplied path and the root did not resolve under it, so nothing was
    /// stored.
    /// </summary>
    Refused,

    /// <summary>The path named is none of the host's configured library paths.</summary>
    NotALibraryRoot,

    /// <summary>No instance is configured to ask, so nothing could be established either way.</summary>
    NotConfigured,
}

/// <summary>Where an operator states one Cove library root is on the connected instance.</summary>
/// <param name="CoveRoot">
/// The library root the mapping is for. A mapping is stored only for one of the host's configured
/// library paths, and is removed for any path.
/// </param>
/// <param name="InstancePath">
/// Where the instance holds that root. Blank removes the mapping already stored for it.
/// </param>
public sealed record FolderMappingSaveRequest(string CoveRoot, string InstancePath);

/// <summary>What one save came to, and what the instance was asked about.</summary>
/// <remarks>
/// <c>Refusal</c> says why the root did not resolve, and is null where nothing was refused.
/// <c>Tried</c> holds the paths the instance was asked about, and is empty where no probe ran.
/// </remarks>
public sealed record FolderMappingSaveResult(
    FolderMappingSaveOutcome Outcome,
    FolderAgreementRefusal? Refusal,
    IReadOnlyList<string> Tried);

/// <summary>Why one Cove library root has no agreed spelling on the connected instance.</summary>
/// <remarks>
/// Stored in the options blob and served to the settings page, so the wire spelling is declared on
/// the type. An equivalent converter on a serializer options object would outrank this one.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum FolderAgreementRefusal
{
    /// <summary>The instance declares no root to rebuild a tail under.</summary>
    InstanceDeclaresNoRoot,

    /// <summary>The library holds no file under this root to establish an agreement from.</summary>
    NoFileToProbeWith,

    /// <summary>No candidate held a file of the size the library holds.</summary>
    NothingResolved,

    /// <summary>Several candidates held one, so which of them the root means is not established.</summary>
    MoreThanOneResolved,

    /// <summary>
    /// The instance was asked and its answer could not be read, so nothing was established either
    /// way. Distinct from <see cref="NothingResolved"/>, which is an answer.
    /// </summary>
    ProbeCouldNotBeRead,

    /// <summary>The folder sits under none of the host's configured library roots.</summary>
    FolderUnderNoLibraryRoot,
}

/// <summary>What the settings page says about one Cove library folder.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum LibraryPathState
{
    /// <summary>The folder has a path on the instance.</summary>
    Found,

    /// <summary>
    /// The instance has the folder under no path Cove knows, and nothing has needed it to. Cove may
    /// hold folders the instance has nothing to do with, so a reader has nothing to correct.
    /// </summary>
    NotFoundInWhisparr,

    /// <summary>
    /// Cove holds no scanned video in the folder to look for, and nothing has needed its path.
    /// </summary>
    NoScannedVideo,

    /// <summary>
    /// Cove holds no scanned video in the folder, and a check or a run needed its path or a reader
    /// stated one. No typed path can be checked until Cove holds a video there.
    /// </summary>
    NeedsScannedVideo,

    /// <summary>
    /// The folder has no path on the instance, and a check or a run needed one, a reader stated one
    /// that no longer works, or more than one path fits. A reader has to state the path.
    /// </summary>
    NeedsPath,

    /// <summary>The instance could not be asked, or its answer could not be read.</summary>
    NotRead,

    /// <summary>
    /// A path is stored for the folder, and the folder is no longer one of the host's library paths.
    /// </summary>
    NoLongerALibraryPath,
}

/// <summary>One Cove library folder and the path the instance reaches it at.</summary>
/// <remarks>
/// InstancePath is the path in force. It is null except where State is
/// <see cref="LibraryPathState.Found"/>. Mapping is the path a reader stated, and null where Cove
/// works the path out itself, so a line with both states a path the reader set. Mapping stays beside
/// a Refusal, because the instance's answer decides on every read.
/// <para>
/// Refusal says why InstancePath is null, as the instance answers now. It is also null where the
/// folder is no longer a library path. PathsTried holds at most
/// <see cref="OutboundRootRefusal.PathsTriedKept"/> paths and is empty where nothing is refused.
/// </para>
/// </remarks>
public sealed record FolderAgreementRootLine(
    string Root,
    LibraryPathState State,
    string? InstancePath,
    string? Mapping,
    FolderAgreementRefusal? Refusal,
    IReadOnlyList<string> PathsTried);

/// <summary>Every Cove library folder, as the settings page reads them.</summary>
/// <remarks>
/// Roots has one line for each of the host's configured library paths, in the host's order, then one
/// for each stored path whose folder is no longer one of them.
/// </remarks>
public sealed record FolderAgreementView(IReadOnlyList<FolderAgreementRootLine> Roots);
