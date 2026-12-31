using WhisparrSync.Contracts;
using static WhisparrSync.Whisparr.WhisparrPayloadReader;

namespace WhisparrSync.Whisparr;

/// <summary><c>Locked</c> is false while the user can still change the source.</summary>
internal sealed record StatedMetadataSource(MetadataSource Source, bool Locked);

/// <summary>Null is a setting Whisparr does not state.</summary>
internal sealed record MediaManagementSettings(bool? LinksIntoPlace, bool? RenamesFolders);

internal static class WhisparrSettingsProjector
{
    internal const string HardLinkSetting = "copyUsingHardlinks";

    internal const string RenameFoldersSetting = "autoRenameFolders";

    internal const string TitleSearchSetting = "searchTitleOnly";

    internal const string RssSyncIntervalSetting = "rssSyncInterval";

    internal static readonly string[] StartDateTagSettings =
        ["whisparrAlwaysExcludeStudiosAfterTag", "whisparrAlwaysExcludePerformersAfterTag"];

    internal static string MemberOf(SetupSetting setting)
        => setting switch
        {
            SetupSetting.RenameFolders => RenameFoldersSetting,
            SetupSetting.HardLinks => HardLinkSetting,
            SetupSetting.TitleSearch => TitleSearchSetting,
            SetupSetting.SceneFolders or _
                => throw new ArgumentOutOfRangeException(nameof(setting), setting, "Not a flag of Whisparr."),
        };

    internal static MediaManagementSettings? MediaManagement(string body)
        => ObjectIn(body) is { } settings
            ? new MediaManagementSettings(Flag(settings, HardLinkSetting), Flag(settings, RenameFoldersSetting))
            : null;

    internal static bool? MonitorsNewItems(string body)
        => ObjectIn(body) is { } settings ? Flag(settings, "whisparrMonitorNewItems") : null;

    internal static int? RssSyncInterval(string body)
        => (int?)WholeNumber(ObjectIn(body), RssSyncIntervalSetting);

    // One that is on is enough. Null where none is on and one is not stated.
    internal static bool? SearchesTitles(string body)
        => ObjectIn(body) is { } settings
            ? Flag(settings, TitleSearchSetting) | Flag(settings, "searchStudioTitle") | Flag(settings, "searchTitleDate")
            : null;

    // Null where the answer names a source this extension does not read.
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
