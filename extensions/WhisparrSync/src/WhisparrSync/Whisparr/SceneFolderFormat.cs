using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace WhisparrSync.Whisparr;

/// <summary>
/// Whisparr's format of the folder that a scene's downloads go to. Where the folder is named for the scene
/// alone, Whisparr deletes the whole folder with the scene. Where scenes share it, Whisparr deletes only the
/// scene's own files.
/// </summary>
/// <remarks>
/// Whisparr decides that from the format, and not from what the folder holds. So a scene in one of Cove's own
/// folders, beside other videos, is safe only with a format that scenes share.
/// </remarks>
internal static partial class SceneFolderFormat
{
    private const string Member = "sceneFolderFormat";

    private const string FileMember = "standardSceneFormat";

    private const string StudioFolder = "{Studio CleanTitle}";

    /// <summary>Null where the settings do not state the format.</summary>
    internal static bool? IsShared(JsonObject naming)
        => WhisparrPayloadReader.Text(naming, Member) is { } format ? !NamesTheScene(LastFolderOf(format)) : null;

    /// <summary>Has the scenes of a studio share one folder.</summary>
    /// <remarks>
    /// Whisparr refuses a shared folder while the names of its files hold neither the date nor the id of the
    /// scene, also where it does not rename files. So the date is added to such names.
    /// </remarks>
    internal static void Share(JsonObject naming)
    {
        if (WhisparrPayloadReader.Text(naming, Member) is { } format)
        {
            naming[Member] = Shared(format);
        }

        if (WhisparrPayloadReader.Text(naming, FileMember) is { } names && !NameToken().IsMatch(names))
        {
            naming[FileMember] = names + " {Release-Date}";
        }
    }

    // Whisparr refuses a format without the title of the studio.
    internal static string Shared(string format)
    {
        while (NamesTheScene(LastFolderOf(format)))
        {
            format = format[..^LastFolderOf(format).Length].TrimEnd('/', '\\');
        }

        if (StudioToken().IsMatch(format))
        {
            return format;
        }

        var separator = format.Contains('\\', StringComparison.Ordinal) ? '\\' : '/';
        return format.Length == 0 ? StudioFolder : format + separator + StudioFolder;
    }

    private static string LastFolderOf(string format)
    {
        var trimmed = format.TrimEnd('/', '\\');
        return format[(trimmed.LastIndexOfAny(['/', '\\']) + 1)..];
    }

    private static bool NamesTheScene(string folder) => SceneToken().IsMatch(folder);

    // The names that Whisparr takes as those of one scene.
    [GeneratedRegex(@"\{[\[(]*(?:(?:Scene|Release|Movie|Original)[ ._-]|StashId|TmdbId|ImdbId)", RegexOptions.IgnoreCase)]
    private static partial Regex SceneToken();

    [GeneratedRegex(@"\{[- ._\[(]*(?:Release[- ._]+Date|Scene[- ._]+ForeignId)", RegexOptions.IgnoreCase)]
    private static partial Regex NameToken();

    [GeneratedRegex(@"\{Studio[ ._-](?:Clean)?(?:Original)?(?:Title|Filename)", RegexOptions.IgnoreCase)]
    private static partial Regex StudioToken();
}
