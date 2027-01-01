using System.Text.Json;
using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Options;

/// <summary>
/// What a second delivery that names a different file does to the item. Neither value moves,
/// renames or deletes a file on disk. The converter is declared on the type, because one on a
/// serializer options object would override it.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum UpgradeBehavior
{
    /// <summary>
    /// Attach the new file beside the old one. The item keeps both, unless Whisparr deleted the old
    /// one from the folder of the new one.
    /// </summary>
    Add,

    /// <summary>Attach the new file and detach the old file's row from the item.</summary>
    Replace,
}

/// <summary>
/// What Whisparr is told about a scene whose file was deleted in Cove, where no video in Cove has
/// the scene any more. No value deletes a file or a scene in Whisparr.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum DeletedFileBehavior
{
    /// <summary>Whisparr stops downloading the scene by itself. The user can monitor it again.</summary>
    Unmonitor,

    /// <summary>
    /// Unmonitor the scene and put it on Whisparr's exclusion list, so it stays out until the user
    /// removes the exclusion.
    /// </summary>
    Exclude,

    /// <summary>Tell Whisparr nothing, so it can download the scene again.</summary>
    KeepMonitored,
}

/// <summary>
/// What Cove does with a new video once it has an ID from the metadata source Whisparr uses. No value has
/// Whisparr download anything.
/// </summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum NewVideoBehavior
{
    /// <summary>Tell Whisparr nothing. The library sync still covers the video.</summary>
    DoNothing,

    /// <summary>Link the file to the scene, where Whisparr has it.</summary>
    Link,

    /// <summary>
    /// The same, and add a scene Whisparr does not have, unmonitored. One on Whisparr's exclusion list is
    /// left out.
    /// </summary>
    AddAndLink,
}

/// <summary>Which performers credited on scenes Whisparr holds Cove lists in Whisparr.</summary>
/// <remarks>
/// Whisparr keeps a performer credited on a scene it holds as a hidden, unmonitored record. Listing
/// one makes it visible on Whisparr's Performers page and leaves it unmonitored, so nothing is
/// downloaded for it. No value hides a performer that is already listed.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum PerformersInWhisparr
{
    /// <summary>List none, which is what Whisparr does by itself.</summary>
    HiddenByWhisparr,

    /// <summary>List the performers in the entity's scenes that the Cove library holds.</summary>
    InScenesYouOwn,

    /// <summary>List the performers in every scene Whisparr holds for the entity.</summary>
    InEveryScene,
}

internal sealed record WhisparrSyncInstanceSettings
{
    /// <summary>One per Cove library root.</summary>
    public List<OutboundRootMapping> OutboundMappings { get; init; } = [];

    /// <summary>The Cove library roots that Whisparr established no path for.</summary>
    public List<OutboundRootRefusal> OutboundRefusals { get; init; } = [];

    /// <summary>The Whisparr roots whose imports Cove could not open.</summary>
    public List<ImportRootRefusals> ImportRefusals { get; init; } = [];
}

/// <summary>Everything Whisparr Sync persists except its secrets, as one JSON blob.</summary>
/// <remarks>
/// Every member is a scalar, or a collection as short as Whisparr's own list of root folders or
/// indexers. Nothing per file, entity or scene may join it: Cove's bulk extension-data route
/// serialises every value an extension owns, so one oversized value fails the whole settings page.
/// The API key and the callback secret live in a table of this extension, which that route cannot
/// reach.
/// </remarks>
internal sealed record WhisparrSyncOptions
{
    /// <summary>Null when none has ever been configured.</summary>
    public WhisparrSyncConnection? Connection { get; init; }

    // The address is stored beside this blob, so there can be an address and no record for it.
    internal WhisparrSyncConnection ConnectionOrNew(DateTimeOffset now)
        => Connection ?? WhisparrSyncConnection.MadeAt(now);

    /// <summary>
    /// The host in the callback address that Whisparr last accepted, whether the user typed it or
    /// Cove found it. While blank, the host is the one the request arrived on.
    /// </summary>
    public string CallbackHost { get; init; } = "";

    public UpgradeBehavior UpgradeBehavior { get; init; } = UpgradeBehavior.Add;

    public DeletedFileBehavior DeletedFileBehavior { get; init; } = DeletedFileBehavior.Unmonitor;

    public PerformersInWhisparr PerformersInWhisparr { get; init; } = PerformersInWhisparr.InScenesYouOwn;

    /// <summary>
    /// Read only by the Open in Whisparr links. Blank, or a value that is not an absolute http or
    /// https URL, means the address Cove reaches Whisparr on.
    /// </summary>
    public string WhisparrWebAddress { get; init; } = "";

    /// <summary>
    /// A running total. The mark moves past a record a pass could not take, so no later success
    /// clears it. Only the user's dismiss does.
    /// </summary>
    public int RecordsContained { get; init; }

    /// <summary>Files Cove adds after this mark are linked to Whisparr. Null while
    /// <see cref="NewVideoBehavior"/> is to do nothing.</summary>
    /// <remarks>
    /// The save that turns the setting on stamps its own instant, so files already in the library
    /// are left to the library sync. Each page of a run moves the mark to the newest file it
    /// reached. A run that stops because Whisparr's answer about a file's scene could not be read
    /// leaves it just before that file.
    /// </remarks>
    public LinkAfterScanMark? LinkAfterScan { get; init; }

    internal NewVideoBehavior NewVideoBehavior => LinkAfterScan switch
    {
        null => NewVideoBehavior.DoNothing,
        { AddsMissing: true } => NewVideoBehavior.AddAndLink,
        _ => NewVideoBehavior.Link,
    };

    public WhisparrSyncInstanceSettings InstanceSettings { get; init; } = new();

    /// <summary>
    /// Carries no enum converter, because one here would override the spelling each enum declares
    /// on its type. Case-insensitive, so that a hand-edited blob can be read.
    /// </summary>
    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static string Persisted(WhisparrSyncOptions options)
        => JsonSerializer.Serialize(options, JsonOptions);
}
