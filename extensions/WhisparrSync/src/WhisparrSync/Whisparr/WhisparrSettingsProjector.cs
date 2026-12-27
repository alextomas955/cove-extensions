using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary>The metadata source an instance states, and whether its owner can still change it.</summary>
internal sealed record StatedMetadataSource(MetadataSource Source, bool Locked);

/// <summary>The media management settings the setup check reads. Null is one the instance does not state.</summary>
internal sealed record MediaManagementSettings(bool? LinksIntoPlace, bool? RenamesFolders);

// What the instance states in its settings resources.
internal static class WhisparrSettingsProjector
{
    internal const string HardLinkSetting = "copyUsingHardlinks";

    internal const string RenameFoldersSetting = "autoRenameFolders";

    internal static string MemberOf(SetupSetting setting)
        => setting switch
        {
            SetupSetting.RenameFolders => RenameFoldersSetting,
            SetupSetting.HardLinks => HardLinkSetting,
            _ => throw new ArgumentOutOfRangeException(nameof(setting), setting, "Not a setting of Whisparr."),
        };

    internal static MediaManagementSettings? MediaManagement(string body)
        => ObjectIn(body) is { } settings
            ? new MediaManagementSettings(Flag(settings, HardLinkSetting), Flag(settings, RenameFoldersSetting))
            : null;

    internal static bool? MonitorsNewItems(string body)
        => ObjectIn(body) is { } settings ? Flag(settings, "whisparrMonitorNewItems") : null;

    // Null where the answer names a source this product does not read.
    internal static StatedMetadataSource? SourceIn(string body)
        => ObjectIn(body) is { } settings && SourceNamed(Text(settings, "sceneMetadataSource")) is { } source
            ? new StatedMetadataSource(source, Flag(settings, "locked") == true)
            : null;

    private static MetadataSource? SourceNamed(string? named)
        => named?.ToUpperInvariant() switch
        {
            "STASHDB" => MetadataSource.StashDb,
            "TPDB" => MetadataSource.ThePornDb,
            _ => null,
        };
}
