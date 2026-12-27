using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Options;

/// <summary>What this extension has learnt about the connected instance, beside the connection.</summary>
/// <remarks>
/// The address is not here. It is stored once, in the credential row an outbound request is built
/// from, so the settings page and the request cannot describe different instances. Every member
/// below describes whichever instance that row named when it was written, and a save that moves the
/// address clears them.
/// <para>
/// <see cref="LastReachableAtUtc"/> is when a connection test last found a Whisparr at the stored
/// address that took the key. No other request writes it.
/// </para>
/// </remarks>
internal sealed record WhisparrSyncConnection
{
    /// <summary>The longest reported version string this keeps.</summary>
    public const int RecordedVersionMaxLength = 64;

    private readonly string? _recordedVersion;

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
    /// A new record starts <see cref="ClockDifference"/> before it was made, because Whisparr dates its
    /// history by its own clock. The first pass reads back to there and imports nothing older.
    /// <para>
    /// Rotating the API key does not reset it: the key lives in a table this record knows nothing
    /// about, and a save that leaves the address where it points keeps this whole connection. A save
    /// that moves the address replaces the connection, and the mark starts again at that save, because
    /// a different address is a different instance with its own history.
    /// </para>
    /// </remarks>
    public required DateTimeOffset BackstopWatermarkUtc { get; init; }

    /// <summary>How far the instance's clock and Cove's can be apart.</summary>
    internal static readonly TimeSpan ClockDifference = TimeSpan.FromMinutes(5);

    internal static WhisparrSyncConnection MadeAt(DateTimeOffset now)
        => new() { BackstopWatermarkUtc = now - ClockDifference };

    /// <summary>The highest history record id a backstop pass has handed to the import.</summary>
    /// <remarks>
    /// Null until a pass has taken a record. Whisparr dates its history to the second, so a record can
    /// carry the mark's date and still be one no pass has read. Its id is then higher than this.
    /// </remarks>
    public long? BackstopNewestRecordId { get; init; }

    /// <summary>When a library run last finished against this instance, or null while none has.</summary>
    /// <remarks>A run that was cancelled or reached no instance does not move it.</remarks>
    public DateTimeOffset? LastLibrarySyncAtUtc { get; init; }

    /// <summary>
    /// The quality profile every add names, or null where it takes Whisparr's first one.
    /// </summary>
    public ChosenQualityProfile? ChosenQualityProfile { get; init; }
}

/// <summary>The rename settings of one instance that were on until Cove turned them off.</summary>
/// <remarks>Never all false: a record naming no setting is stored as none.</remarks>
internal sealed record RenamingTurnedOff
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
