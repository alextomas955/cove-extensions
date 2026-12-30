using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Options;

/// <summary>
/// What this extension has learnt about the connected Whisparr. The address is stored only in the
/// credential row, so the settings page and a request cannot name different ones. A save that moves
/// the address clears every member here but <see cref="DownloadsTurnedOff"/>.
/// </summary>
internal sealed record WhisparrSyncConnection
{
    public const int RecordedVersionMaxLength = 64;

    private readonly string? _recordedVersion;

    /// <summary>
    /// Null while no test has read one. Shortened here, because Whisparr decides the length and
    /// Cove's bulk extension-data route serves this blob whole.
    /// </summary>
    public string? RecordedVersion
    {
        get => _recordedVersion;
        init => _recordedVersion = BoundedText.Shorten(value, RecordedVersionMaxLength);
    }

    public DateTimeOffset? LastReachableAtUtc { get; init; }

    /// <summary>
    /// Moved off <see cref="RegistrationStatus.NotCheckedYet"/> only by a read of Whisparr's own
    /// notification list.
    /// </summary>
    public RegistrationStatus CallbackRegistration { get; init; } = RegistrationStatus.NotCheckedYet;

    public RenamingTurnedOff? RenamingTurnedOff { get; init; }

    /// <summary>
    /// Null while Cove holds no pause of Whisparr's downloads. It is the only copy of what a resume
    /// needs, so a save that moves the address keeps it. A resume then turns on only an indexer that
    /// the new address also has.
    /// </summary>
    public DownloadsTurnedOff? DownloadsTurnedOff { get; init; }

    /// <summary>
    /// Null until a callback arrives. Whisparr's check of the address counts as one.
    /// </summary>
    public CallbackSecretPosition? LastCallbackSecretPosition { get; init; }

    /// <summary>
    /// Null until an import arrives. An event this extension ignores, such as Whisparr's check of
    /// the address, leaves it unchanged.
    /// </summary>
    public DateTimeOffset? LastImportAtUtc { get; init; }

    /// <summary>The date of the newest history record the last backstop pass saw.</summary>
    /// <remarks>
    /// A new connection starts <see cref="ClockDifference"/> before it was made, because Whisparr
    /// dates its history by its own clock. The first pass imports nothing older.
    /// </remarks>
    public required DateTimeOffset BackstopWatermarkUtc { get; init; }

    /// <summary>How far Whisparr's clock and Cove's can be apart.</summary>
    internal static readonly TimeSpan ClockDifference = TimeSpan.FromMinutes(5);

    internal static WhisparrSyncConnection MadeAt(DateTimeOffset now)
        => new() { BackstopWatermarkUtc = now - ClockDifference };

    /// <summary>
    /// Null until a pass has taken a record. Whisparr dates its history to the second, so a record
    /// no pass has read can carry the mark's date. Its id is then higher than this.
    /// </summary>
    public long? BackstopNewestRecordId { get; init; }

    /// <summary>A run that was cancelled or did not reach Whisparr does not move it.</summary>
    public DateTimeOffset? LastLibrarySyncAtUtc { get; init; }

    /// <summary>
    /// True from the start of a library sync until it ends in any way. A stop of Cove does not end one,
    /// so it stays true where Cove stopped before the sync did.
    /// </summary>
    public bool LibrarySyncIsUnfinished { get; init; }

    /// <summary>Null where an add takes Whisparr's first one.</summary>
    public ChosenQualityProfile? ChosenQualityProfile { get; init; }
}

/// <summary>What was on in Whisparr until Cove paused its downloads.</summary>
internal sealed record DownloadsTurnedOff
{
    /// <summary>When the first press was made. A press that finishes the pause keeps it.</summary>
    public required DateTimeOffset PausedAtUtc { get; init; }

    /// <summary>In minutes, and zero where it was off before the pause.</summary>
    public required int RssSyncInterval { get; init; }

    /// <summary>Whisparr's own ids of the indexers it searched by itself.</summary>
    public required IReadOnlyList<int> IndexerIds { get; init; }
}

/// <summary>
/// The rename settings that were on until Cove turned them off. Never all false: a record naming no
/// setting is stored as none.
/// </summary>
internal sealed record RenamingTurnedOff
{
    public bool Movies { get; init; }

    public bool Scenes { get; init; }

    /// <summary>
    /// Never offered back, because setup fails with the setting on, with or without Renamer.
    /// </summary>
    public bool Folders { get; init; }

    /// <summary>Whether the user has been told, while Renamer was active.</summary>
    public bool Acknowledged { get; init; }

    internal RenamingFlags Flags => new(Movies, Scenes);

    // A setting Whisparr has on was turned on again by the user.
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
