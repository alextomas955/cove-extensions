using System.Text.Json;
using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace WhisparrSync.Options;

/// <summary>What a redelivery naming a different file does to the item that already exists.</summary>
/// <remarks>
/// Neither value moves, renames or deletes a file in either system's storage. The wire spelling is
/// declared on the type; an equivalent converter in a serializer options collection would outrank it
/// rather than duplicate it.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum UpgradeBehavior
{
    /// <summary>
    /// Attach the new file beside the old one. The item keeps both files, unless the instance deleted
    /// the old one from the folder of the new one.
    /// </summary>
    Add,

    /// <summary>Attach the new file and detach the superseded file's row from the item.</summary>
    Replace,
}

/// <summary>Which performers credited on scenes Whisparr holds Cove lists in Whisparr.</summary>
/// <remarks>
/// Whisparr keeps a performer credited on a scene it holds as a hidden, unmonitored record. Listing
/// one makes it visible on Whisparr's Performers page and leaves it unmonitored, so Whisparr
/// downloads nothing for it. No value hides a performer that is already listed. The Link my files run
/// lists an entity's performers, and the worker lists those of each scene an import took in.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum PerformersInWhisparr
{
    /// <summary>List none. Whisparr's own behaviour.</summary>
    HiddenByWhisparr,

    /// <summary>List the performers in the entity's scenes that the Cove library holds.</summary>
    InScenesYouOwn,

    /// <summary>List the performers in every scene Whisparr holds for the entity.</summary>
    InEveryScene,
}

/// <summary>
/// How the paths of Cove and of the connected instance pair up: what an operator stated, and what is
/// still outstanding.
/// </summary>
internal sealed record WhisparrSyncInstanceSettings
{
    /// <summary>The paths an operator stated for the instance, one per Cove library root.</summary>
    public List<OutboundRootMapping> OutboundMappings { get; init; } = [];

    /// <summary>The Cove library roots the instance established no path for.</summary>
    public List<OutboundRootRefusal> OutboundRefusals { get; init; } = [];

    /// <summary>The instance roots whose imports Cove could not open.</summary>
    public List<ImportRootRefusals> ImportRefusals { get; init; } = [];
}

/// <summary>
/// Everything Whisparr Sync persists except the API key, as one bounded JSON blob under the store's
/// <c>options</c> key.
/// </summary>
/// <remarks>
/// Every member here is a scalar or a collection whose length is fixed by design, so the whole blob
/// stays O(1) in the size of the library. Nothing per-file, per-entity or per-scene may join it:
/// Cove's bulk extension-data route serialises every value an extension owns, so one oversized value
/// fails the whole settings page.
/// <para>
/// The API key is deliberately absent, and so is the inbound callback secret. Both live in a table
/// this extension owns, which that same bulk route cannot reach.
/// </para>
/// </remarks>
internal sealed record WhisparrSyncOptions
{
    /// <summary>The connection, or null when none has ever been configured.</summary>
    public WhisparrSyncConnection? Connection { get; init; }

    // The address is stored beside this blob, so there can be an address and no record for it.
    internal WhisparrSyncConnection ConnectionOrNew(DateTimeOffset now)
        => Connection ?? new WhisparrSyncConnection { BackstopWatermarkUtc = now };

    /// <summary>The host in the callback address that Whisparr last accepted.</summary>
    /// <remarks>
    /// Stored once Whisparr has reached Cove there and holds the registration, whether a person typed
    /// the address or Cove found it. Blank while Whisparr has accepted none, and the host is then the
    /// one the request arrived on.
    /// </remarks>
    public string CallbackHost { get; init; } = "";

    public UpgradeBehavior UpgradeBehavior { get; init; } = UpgradeBehavior.Add;

    /// <summary>Which performers Cove lists in Whisparr.</summary>
    public PerformersInWhisparr PerformersInWhisparr { get; init; } = PerformersInWhisparr.InScenesYouOwn;

    /// <summary>Where a browser opens Whisparr's web interface, as the person typed it.</summary>
    /// <remarks>
    /// Read only by the Open in Whisparr links. Blank, or a value that is not an absolute http or
    /// https URL, means the address Cove reaches Whisparr on.
    /// </remarks>
    public string WhisparrWebAddress { get; init; } = "";

    /// <summary>How many history records a backstop pass could not take, over every pass.</summary>
    /// <remarks>
    /// A running total rather than a streak: the mark moves past a contained record, so this channel
    /// never offers it again and no later success clears the total. Only the reader's dismiss does.
    /// </remarks>
    public int RecordsContained { get; init; }

    /// <summary>Files Cove adds after this mark are linked to Whisparr after each library scan.</summary>
    /// <remarks>
    /// Null while that setting is off, which is the default. The save that turns the setting on
    /// stamps the instant of the save, so files already in the library are left to the library sync.
    /// Each page of a run moves it to the newest file the page reached, so a cancelled run leaves it
    /// at the last page it finished. A run that stops because Whisparr's answer about a file's scene
    /// could not be read leaves it just before that file.
    /// </remarks>
    public LinkAfterScanMark? LinkAfterScan { get; init; }

    public WhisparrSyncInstanceSettings InstanceSettings { get; init; } = new();

    /// <summary>
    /// Shared serializer settings used by both save and load, so the round-trip is symmetric.
    /// </summary>
    /// <remarks>
    /// Case-insensitive, which keeps a hand-edited blob readable. It carries no enum converter: each
    /// enum declares its own spelling on the type, and a converter here would outrank that
    /// declaration.
    /// </remarks>
    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>These options as the blob they are stored as.</summary>
    /// <remarks>
    /// What a writer compares. A member that does not reach the blob cannot make a write vanish,
    /// because there is nothing of it to write.
    /// </remarks>
    public static string Persisted(WhisparrSyncOptions options)
        => JsonSerializer.Serialize(options, JsonOptions);
}
