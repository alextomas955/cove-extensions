using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Options;

// Shortens a string whose length something outside this product decides. Each caller declares its
// own ceiling.
internal static class BoundedText
{
    // A null is returned as null, so a member that distinguishes "never set" from "empty" keeps
    // that distinction and a member that does not coalesces at its own accessor.
    internal static string? Shorten(string? text, int maxLength)
        => text is null || text.Length <= maxLength ? text : text[..maxLength];
}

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

/// <summary>The quality profile the reader chose for what Cove adds.</summary>
/// <remarks>
/// Whisparr is asked for the profile by <c>Id</c>. <c>Name</c> is what it was called when it was
/// chosen, for a sentence about a profile Whisparr no longer has.
/// </remarks>
public sealed record ChosenQualityProfile
{
    /// <summary>The longest name this keeps.</summary>
    public const int NameMaxLength = 128;

    private readonly string _name = "";

    public int Id { get; init; }

    public string Name
    {
        get => _name;
        init => _name = BoundedText.Shorten(value, NameMaxLength) ?? "";
    }
}

/// <summary>What this extension has learnt about the connected instance, beside the connection.</summary>
/// <remarks>
/// The address is not here. It is stored once, in the credential row an outbound request is built
/// from, so the settings page and the request cannot describe different instances. Every member
/// below describes whichever instance that row named when it was written, and a save that moves the
/// address clears them.
/// <para>
/// <see cref="LastReachableAtUtc"/> is as recent as the last connection test of the stored address
/// that the instance answered, including one that turned the key down. No other request writes it.
/// </para>
/// </remarks>
public sealed record WhisparrSyncConnection
{
    /// <summary>The longest reported version string this keeps.</summary>
    public const int RecordedVersionMaxLength = 64;

    /// <summary>The longest root folder path this keeps, which is the longest one Linux opens.</summary>
    public const int RootFolderMaxLength = 4096;

    private readonly string? _recordedVersion;
    private readonly string? _rootFolder;

    /// <summary>The version string the instance sent, or null while no test has read one.</summary>
    /// <remarks>
    /// Shortened to <see cref="RecordedVersionMaxLength"/> here rather than at the write that records
    /// it. The instance decides how long its own version string is, and this blob is served whole by
    /// the host's bulk extension-data route.
    /// </remarks>
    public string? RecordedVersion
    {
        get => _recordedVersion;
        init => _recordedVersion = BoundedText.Shorten(value, RecordedVersionMaxLength);
    }

    public DateTimeOffset? LastReachableAtUtc { get; init; }

    /// <summary>Whether this product's callback is registered here, as of the last check.</summary>
    /// <remarks>
    /// Moved off <see cref="RegistrationStatus.NotCheckedYet"/> only by a read of this instance's own
    /// notification list.
    /// </remarks>
    public RegistrationStatus CallbackRegistration { get; init; } = RegistrationStatus.NotCheckedYet;

    /// <summary>Which of this instance's rename settings were turned off for Renamer, or null.</summary>
    public RenamingTurnedOff? RenamingTurnedOff { get; init; }

    /// <summary>Where the most recent inbound callback from this instance carried its secret.</summary>
    /// <remarks>Null until one arrives. Whisparr's check of the address counts as one.</remarks>
    public CallbackSecretPosition? LastCallbackSecretPosition { get; init; }

    /// <summary>When the most recent import delivery from this instance arrived.</summary>
    /// <remarks>
    /// Null until one arrives, which distinguishes "registered, no imports received yet" from
    /// "registered and delivering". An event this product ignores, Whisparr's check of the address
    /// among them, leaves it unchanged.
    /// </remarks>
    public DateTimeOffset? LastImportAtUtc { get; init; }

    /// <summary>The date of the newest history record the last backstop pass saw.</summary>
    /// <remarks>
    /// A save that connects an address sets it to the time of the save. A pass that finds it null,
    /// on a record written before saves set it, writes a fresh mark at the current position and
    /// imports nothing.
    /// <para>
    /// Rotating the API key does not reset it: the key lives in a table this record knows nothing
    /// about, and a save that leaves the address where it points keeps this whole connection. A save
    /// that moves the address replaces the connection, and the mark starts again at that save, because
    /// a different address is a different instance with its own history.
    /// </para>
    /// </remarks>
    public DateTimeOffset? BackstopWatermarkUtc { get; init; }

    /// <summary>The highest history record id a backstop pass has handed to the import.</summary>
    /// <remarks>
    /// Null until a pass has taken a record. Whisparr dates its history to the second, so a record can
    /// carry the mark's date and still be one no pass has read. Its id is then higher than this.
    /// </remarks>
    public long? BackstopNewestRecordId { get; init; }

    /// <summary>When a library run last finished against this instance, or null while none has.</summary>
    /// <remarks>A run that was cancelled or reached no instance does not move it.</remarks>
    public DateTimeOffset? LastLibrarySyncAtUtc { get; init; }

    /// <summary>The quality profile every add names, or null where it takes Whisparr's first one.</summary>
    public ChosenQualityProfile? QualityProfile { get; init; }

    /// <summary>
    /// The root folder an add names where no file decides one, or null where it takes Whisparr's
    /// first one.
    /// </summary>
    /// <remarks>As the instance spells it.</remarks>
    public string? RootFolder
    {
        get => _rootFolder;
        init => _rootFolder = BoundedText.Shorten(value, RootFolderMaxLength);
    }
}

/// <summary>What the connected instance answered about the folders it holds.</summary>
/// <remarks>
/// Every member here is keyed on a path the connected instance declares. Held in a nullable slot:
/// null means the instance has never answered, which is a different state from one whose folders
/// all resolved and left nothing outstanding.
/// </remarks>
public sealed record WhisparrSyncInstanceSettings
{
    private readonly List<OutboundRootMapping> _outboundMappings = [];
    private readonly List<OutboundRootRefusal> _outboundRefusals = [];
    private readonly List<ImportRootRefusals> _importRefusals = [];

    /// <summary>The paths an operator stated for the instance, one per Cove library root.</summary>
    public List<OutboundRootMapping> OutboundMappings
    {
        get => _outboundMappings;
        init => _outboundMappings = value ?? [];
    }

    /// <summary>The Cove library roots the instance established no path for.</summary>
    public List<OutboundRootRefusal> OutboundRefusals
    {
        get => _outboundRefusals;
        init => _outboundRefusals = value ?? [];
    }

    /// <summary>The instance roots whose imports Cove could not open.</summary>
    public List<ImportRootRefusals> ImportRefusals
    {
        get => _importRefusals;
        init => _importRefusals = value ?? [];
    }
}

/// <summary>The rename settings of one instance that were on until Cove turned them off.</summary>
/// <remarks>Never all false: a record naming no setting is stored as none.</remarks>
public sealed record RenamingTurnedOff
{
    public bool Movies { get; init; }

    public bool Scenes { get; init; }

    /// <summary>Whether the instance's automatic rename of folders and files was turned off.</summary>
    /// <remarks>
    /// Named while Renamer is active and never offered back after it: with the setting on, setup
    /// fails with or without Renamer.
    /// </remarks>
    public bool Folders { get; init; }

    /// <summary>Whether the person has been told, while Renamer was active.</summary>
    public bool Acknowledged { get; init; }

    internal RenamingFlags Flags => new(Movies, Scenes);

    // A setting the instance has on was turned on again by the person, so it is no longer one Cove
    // turned off.
    internal RenamingTurnedOff? StillOff(RenamingFlags? now, bool foldersOn)
    {
        var left = this with
        {
            Movies = Movies && now is not { Movies: true },
            Scenes = Scenes && now is not { Scenes: true },
            Folders = Folders && !foldersOn,
        };
        return left.Flags.Any || left.Folders ? left : null;
    }
}

/// <summary>The address of each metadata source configured in Cove, where it is not the standard one.</summary>
/// <remarks>
/// A blank slot means the source's standard address. Only a Cove whose provider sits at a
/// non-standard address needs one filled in.
/// </remarks>
public sealed record MetadataProviderEndpoints
{
    public string StashDb { get; init; } = "";

    public string ThePornDb { get; init; } = "";
}

/// <summary>What the backstop pass could not take, as state rather than as a journal.</summary>
/// <remarks>
/// A fixed member set: a thousand passes leave this the same size as one. The settings page's import
/// banner reads it.
/// </remarks>
public sealed record ImportHealthAggregate
{
    /// <summary>How many history records a backstop pass could not take, over every pass.</summary>
    /// <remarks>
    /// A running total rather than a streak: the mark moves past a contained record, so this channel
    /// never offers it again and no later success clears the total. Only the reader's dismiss does.
    /// </remarks>
    public int RecordsContained { get; init; }
}

/// <summary>One offending path and why it was not imported.</summary>
public sealed record ImportRefusalEntry
{
    /// <summary>The longest reported path this keeps.</summary>
    public const int PathMaxLength = 512;

    private readonly string _path = "";

    /// <summary>The path the delivery reported.</summary>
    /// <remarks>
    /// Shortened to <see cref="PathMaxLength"/> here rather than at each writer. A reported path has
    /// no length of its own, and this blob is served whole by the host's bulk extension-data route.
    /// </remarks>
    public string Path
    {
        get => _path;
        init => _path = BoundedText.Shorten(value, PathMaxLength) ?? "";
    }

    public ImportRefusalCause Cause { get; init; }

    /// <summary>What the refused delivery handed the import, so the import can run again.</summary>
    /// <remarks>
    /// Null for an entry stored before deliveries were kept, and for a delivery whose path or
    /// identifier did not fit its bound. Such an entry cannot be run again.
    /// </remarks>
    public ImportRefusalDelivery? Delivery { get; init; }
}

/// <summary>The members of one delivery the import reads, besides its path.</summary>
/// <remarks>
/// A null source, identifier or size is what the delivery carried, not an absence of the record.
/// </remarks>
public sealed record ImportRefusalDelivery
{
    /// <summary>The longest identifier kept. A longer one is not kept at all.</summary>
    /// <remarks>A shortened identifier would name a different scene.</remarks>
    public const int RemoteIdMaxLength = 128;

    public MetadataSource? Source { get; init; }

    public string? RemoteId { get; init; }

    public long? ReportedSize { get; init; }
}

/// <summary>One Whisparr root's refusals since that root's last successful import.</summary>
/// <remarks>
/// <see cref="NewestPaths"/> holds at most <see cref="NewestPathsKept"/> entries. That is a
/// fixed-size design, not a cap on something that grows: a root's line is the same size whatever the
/// library holds, and the refusals are counted rather than listed.
/// <para>
/// <see cref="Root"/> is normalised on the way in, so two spellings of one root differing only by a
/// trailing separator are one entry rather than two.
/// </para>
/// </remarks>
public sealed record ImportRootRefusals
{
    /// <summary>How many of the newest offending paths one root's line holds.</summary>
    public const int NewestPathsKept = 3;

    private readonly string _root = "";
    private readonly List<ImportRefusalEntry> _newestPaths = [];

    public string Root
    {
        get => _root;
        init => _root = NormaliseRoot(value);
    }

    public int CountSinceLastSuccess { get; init; }

    /// <summary>The newest offending paths, newest first.</summary>
    /// <remarks>
    /// Emptied and bounded here rather than by an initialiser, which runs only for an absent key: a
    /// stored blob naming this member as null binds it as null, and the load path's non-null restore
    /// does not descend into a collection's elements to replace it.
    /// </remarks>
    public List<ImportRefusalEntry> NewestPaths
    {
        get => _newestPaths;
        init => _newestPaths = value is null || value.Count <= NewestPathsKept
            ? value ?? []
            : [.. value.Take(NewestPathsKept)];
    }

    /// <summary>
    /// <paramref name="root"/> in the one spelling this aggregate stores it under.
    /// </summary>
    /// <remarks>
    /// Trailing separators are dropped, in both spellings, so a reporter that appends one and a
    /// reporter that does not produce the same entry. A root that is nothing but separators keeps
    /// one, so the root of a filesystem stays addressable. Case is left alone: on the platforms
    /// these paths come from, two casings are two different roots.
    /// </remarks>
    public static string NormaliseRoot(string? root)
    {
        if (string.IsNullOrEmpty(root))
        {
            return "";
        }

        var trimmed = root.TrimEnd('/', '\\');
        return trimmed.Length == 0 ? root[..1] : trimmed;
    }

}

/// <summary>One Cove library root the connected instance established no path for.</summary>
/// <remarks>
/// <see cref="PathsTried"/> holds at most <see cref="PathsTriedKept"/> entries. That is a fixed-size
/// design, not a cap on something that grows: the paths asked about under one root are one per root
/// the instance declares plus the library's own spelling, and the folders under the root do not enter
/// into it.
/// <para>
/// <see cref="Root"/> is normalised on the way in, so two spellings of one root differing only by a
/// trailing separator are one entry rather than two.
/// </para>
/// </remarks>
public sealed record OutboundRootRefusal
{
    /// <summary>How many of the paths asked about one root's entry holds.</summary>
    public const int PathsTriedKept = 3;

    private readonly string _root = "";
    private readonly List<string> _pathsTried = [];

    public string Root
    {
        get => _root;
        init => _root = ImportRootRefusals.NormaliseRoot(value);
    }

    public FolderAgreementRefusal Refusal { get; init; }

    /// <summary>The paths the instance was asked about, in the order they were formed.</summary>
    /// <remarks>
    /// Emptied and bounded here rather than by an initialiser, which runs only for an absent key: a
    /// stored blob naming this member as null binds it as null, and the load path's non-null restore
    /// does not descend into a collection's elements to replace it.
    /// </remarks>
    public List<string> PathsTried
    {
        get => _pathsTried;
        init => _pathsTried = value is null || value.Count <= PathsTriedKept
            ? value ?? []
            : [.. value.Take(PathsTriedKept)];
    }

}

/// <summary>Where an operator states one Cove library root is on the connected instance.</summary>
/// <remarks>
/// A candidate rather than a fact: the probe decides on the save and on every later run alike, so a
/// mapping stored here is never a path anything is handed on trust.
/// <para>
/// Both roots are normalised on the way in, so a path typed with a trailing separator keys and
/// rebuilds the same way one typed without it does.
/// </para>
/// </remarks>
public sealed record OutboundRootMapping
{
    private readonly string _coveRoot = "";
    private readonly string _instanceRoot = "";

    public string CoveRoot
    {
        get => _coveRoot;
        init => _coveRoot = ImportRootRefusals.NormaliseRoot(value);
    }

    /// <summary>Where the instance holds that root, as the operator stated it.</summary>
    public string InstanceRoot
    {
        get => _instanceRoot;
        init => _instanceRoot = ImportRootRefusals.NormaliseRoot(value);
    }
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
public sealed record WhisparrSyncOptions
{
    public const int DefaultBackstopIntervalSeconds = 900;

    /// <summary>The shortest interval a stored value is honoured at.</summary>
    /// <remarks>
    /// A pass cannot run more often than the worker wakes, and the worker builds its wake period from
    /// this.
    /// <para>
    /// Thirty seconds, unless <c>WHISPARRSYNC_BACKSTOP_FLOOR_SECONDS</c> names fewer. That variable is
    /// for the containerized end-to-end suite, which drives the whole backstop path in a real
    /// container against a real clock and otherwise spends a wake period waiting on each pass. It is
    /// read once, and only downward: a larger value, an unparsable one, or none at all leaves the
    /// thirty standing, so nothing an operator sets can make a deployment sweep less often than it
    /// does today.
    /// </para>
    /// </remarks>
    public static int BackstopIntervalFloorSeconds { get; } =
        ShortenedFloorSeconds(Environment.GetEnvironmentVariable(BackstopFloorVariable));

    internal const string BackstopFloorVariable = "WHISPARRSYNC_BACKSTOP_FLOOR_SECONDS";

    internal const int StandardBackstopIntervalFloorSeconds = 30;

    private readonly WhisparrSyncInstanceSettings _instanceSettings = new();

    /// <summary>The floor <paramref name="named"/> asks for, where it asks for a shorter one.</summary>
    /// <remarks>
    /// Takes the value rather than reading the variable, because the floor is read once into a static
    /// and a test that set the variable would be testing whichever test ran first.
    /// </remarks>
    internal static int ShortenedFloorSeconds(string? named)
        => int.TryParse(named, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            && seconds >= 1
            && seconds < StandardBackstopIntervalFloorSeconds
                ? seconds
                : StandardBackstopIntervalFloorSeconds;

    /// <summary>The connection, or null when none has ever been configured.</summary>
    public WhisparrSyncConnection? Connection { get; init; }

    /// <summary>The monitor scope used when a caller does not specify one.</summary>
    /// <remarks>
    /// The default leaves the existing back catalogue unarmed. Both scopes stay non-grabbing whatever
    /// this is set to.
    /// </remarks>
    public MonitorScope DefaultMonitorScope { get; init; } = MonitorScope.FutureScenes;

    /// <summary>Where each metadata source is configured in Cove.</summary>
    /// <remarks>Both slots blank by default, meaning each source's standard address.</remarks>
    public MetadataProviderEndpoints MetadataProviderEndpoints { get; init; } = new();

    /// <summary>The host the callback address is built on before a registration exists.</summary>
    /// <remarks>
    /// Never typed directly: it is stored from the address the user edited, once Whisparr accepted a
    /// registration of it, which is what makes that edit survive a refresh. Blank means the host is
    /// derived from the request.
    /// </remarks>
    public string CallbackHost { get; init; } = "";

    public UpgradeBehavior UpgradeBehavior { get; init; } = UpgradeBehavior.Add;

    /// <summary>Which performers Cove lists in Whisparr.</summary>
    /// <remarks>A stored blob without this member reads as the default.</remarks>
    public PerformersInWhisparr PerformersInWhisparr { get; init; } = PerformersInWhisparr.InScenesYouOwn;

    /// <summary>Where a browser opens Whisparr's web interface, as the person typed it.</summary>
    /// <remarks>
    /// Read only by the Open in Whisparr links. Blank, or a value that is not an absolute http or
    /// https URL, means the address Cove reaches Whisparr on.
    /// </remarks>
    public string WhisparrWebAddress { get; init; } = "";

    /// <summary>How long a backstop pass waits before the next one, in seconds.</summary>
    /// <remarks>
    /// Settable so the containerized end-to-end suite can drive the whole backstop path in a real
    /// container rather than against a fake clock. Read through <see cref="BackstopInterval"/>, which
    /// applies the floor.
    /// </remarks>
    public int BackstopIntervalSeconds { get; init; } = DefaultBackstopIntervalSeconds;

    /// <summary>The interval a backstop pass is actually gated on.</summary>
    /// <remarks>
    /// The floor is applied on the read rather than by refusing a save, so a value that never passed
    /// through a save is still floored.
    /// </remarks>
    [JsonIgnore]
    public TimeSpan BackstopInterval
        => TimeSpan.FromSeconds(Math.Max(BackstopIntervalSeconds, BackstopIntervalFloorSeconds));

    public ImportHealthAggregate ImportHealth { get; init; } = new();

    /// <summary>Files Cove adds after this mark are linked to Whisparr after each library scan.</summary>
    /// <remarks>
    /// Null while that setting is off, which is the default, so a stored blob without this member
    /// reads as off. The save that turns the setting on stamps the instant of the save, so files
    /// already in the library are left to the library sync. Each page of a run moves it to the
    /// newest file the page reached, so a cancelled run leaves it at the last page it finished. A
    /// run that stops because Whisparr's answer about a file's scene could not be read leaves it
    /// just before that file.
    /// </remarks>
    public LinkAfterScanMark? LinkAfterScan { get; init; }

    /// <summary>What the instance answered about its folders, empty where it never has.</summary>
    /// <remarks>A stored blob carrying a null here reads as empty.</remarks>
    public WhisparrSyncInstanceSettings InstanceSettings
    {
        get => _instanceSettings;
        init => _instanceSettings = value ?? new();
    }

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
