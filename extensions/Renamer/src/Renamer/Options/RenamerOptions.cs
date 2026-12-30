using System.Text.Json;
using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace Renamer.Options;

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum CaseTransform { None, Lower, Title }

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum OverflowPolicy { DropAll, KeepFirst }

/// <remarks><see cref="IdAsc"/> applies to performers. Tags keep their input order for it.</remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum SortOrder
{
    NameAsc,

    /// <summary>Keeps the input order.</summary>
    None,

    IdAsc,
}

public sealed record MultiValueOptions
{
    public string Separator { get; init; } = " ";

    /// <summary><c>0</c> means no limit.</summary>
    public int MaxCount { get; init; }

    public OverflowPolicy OnOverflow { get; init; } = OverflowPolicy.DropAll;

    public SortOrder Sort { get; init; } = SortOrder.NameAsc;

    /// <summary>Entity ids. When not empty, only these are kept.</summary>
    public List<int> WhitelistIds { get; init; } = [];

    /// <summary>Entity ids to remove.</summary>
    public List<int> BlacklistIds { get; init; } = [];

    /// <summary>Performers only: genders to drop, case-insensitive.</summary>
    /// <remarks>
    /// Applied before the max-count limit, so a dropped performer frees a place for another one. A
    /// performer with no gender set is always kept.
    /// </remarks>
    public List<string> IgnoreGenders { get; init; } = [];

    /// <summary>Performers only: preferred genders, most preferred first, case-insensitive.</summary>
    /// <remarks>
    /// A stable order applied after <see cref="Sort"/> and before the max-count limit, so it decides which
    /// performers survive the limit. A gender not listed, or none, sorts last.
    /// </remarks>
    public List<string> GenderOrder { get; init; } = [];
}

/// <remarks>
/// <see cref="TargetToken"/> is matched case-insensitively against the <c>Tokens</c> names. The replace
/// is literal and never a regex, so user text in <see cref="Find"/> cannot cause backtracking.
/// </remarks>
public sealed record FieldReplaceRule
{
    public string TargetToken { get; init; } = "";

    /// <summary>A rule with an empty value here is skipped.</summary>
    public string Find { get; init; } = "";

    public string Replace { get; init; } = "";
}

/// <summary>A library path chosen from Cove's own, plus a relative folder template under it.</summary>
/// <remarks>
/// <see cref="Root"/> is checked against Cove's library paths on every plan. When it is gone from Cove
/// or from the disk, the item is skipped with <see cref="Planner.RenamerStatus.SkipRootMissing"/>. An
/// empty <see cref="Root"/> means the library path containing the file, and an empty
/// <see cref="Template"/> means the root itself. With both empty the item stays in its folder.
/// </remarks>
public sealed record Destination
{
    public string Root { get; init; } = "";

    public string Template { get; init; } = "";
}

/// <remarks>
/// <c>null</c> for <see cref="Destination"/> falls through to the global default. A present destination
/// with both parts empty does not: it is an instruction to leave the item in its folder.
/// A matched tag, studio, source-path or unorganized rule wins over the kind's destination.
/// </remarks>
public sealed record KindOptions
{
    public bool Enabled { get; init; } = true;

    public Destination? Destination { get; init; }
}

/// <remarks>
/// Matched against the folder of the item's first file. Without <see cref="IsRegex"/> it must be that
/// folder.
/// </remarks>
public sealed record PathDestinationRule
{
    /// <summary>A rule with an empty value here is skipped.</summary>
    public string Pattern { get; init; } = "";

    public Destination Dest { get; init; } = new();

    public bool IsRegex { get; init; }
}

/// <remarks>
/// Matched like <see cref="PathDestinationRule"/>, and wins over every routing rule. In both, a regex
/// that is invalid is skipped with a log line, and one that times out skips the item.
/// </remarks>
public sealed record ExcludeRule
{
    /// <summary>A rule with an empty value here is skipped.</summary>
    public string Pattern { get; init; } = "";

    public bool IsRegex { get; init; }
}

/// <remarks>
/// Rules that name a tag, studio or performer store its id, so renaming it in Cove does not break them.
/// A save writes only the members declared here, so an older version that saves drops a setting that
/// only a newer version knows.
/// </remarks>
public sealed record RenamerOptions
{
    public string FilenameTemplate { get; init; } = "{$date - }$title{ [$resolution]}";

    /// <summary>The default destination's folder template, relative to <see cref="FolderRoot"/>.</summary>
    /// <remarks>
    /// The planner writes a matched rule's own template into it, so the engine renders only this value.
    /// </remarks>
    public string FolderTemplate { get; init; } = "";

    /// <summary>A Cove library path, or empty for the one containing the file.</summary>
    public string FolderRoot { get; init; } = "";
    public string DateFormat { get; init; } = "yyyy-MM-dd";
    public string DurationFormat { get; init; } = @"hh\-mm\-ss";
    public MultiValueOptions Performers { get; init; } = new();
    public MultiValueOptions Tags { get; init; } = new();
    public string IllegalReplacement { get; init; } = "";    // "" = strip
    public string SpaceReplacement { get; init; } = "";      // "" = keep spaces
    public CaseTransform Case { get; init; } = CaseTransform.None;

    /// <summary>Characters dropped from the rendered name, each taken literally.</summary>
    /// <remarks>
    /// Removed before the illegal characters are replaced, so a character in both sets never becomes
    /// <see cref="IllegalReplacement"/>.
    /// </remarks>
    public string RemoveCharacters { get; init; } = ",#";

    /// <summary>Whether an item with no title takes <c>$title</c> from its first file's name.</summary>
    /// <remarks>
    /// The derived title is saved on the item, so a later rename does not read it back from the renamed
    /// file (see <c>MetadataProjector.DerivedTitle</c>). When this is off, an item with no title is skipped
    /// while <c>title</c> is a required field.
    /// </remarks>
    public bool FilenameAsTitle { get; init; } = true;

    /// <summary>Whether a move deletes the source folder when it leaves that folder empty.</summary>
    /// <remarks>Never a library root, and a failed delete never fails the move.</remarks>
    public bool RemoveEmptyFolder { get; init; }

    public bool AsciiTransliterate { get; init; }

    /// <summary>Whether curly quotes, dashes and ellipses in the rendered name become ASCII.</summary>
    /// <remarks>
    /// Scrapers store typographic punctuation while most file names on disk are ASCII. Without this those
    /// files would be renamed for punctuation alone. Letters are left to <see cref="AsciiTransliterate"/>.
    /// </remarks>
    public bool NormalizePunctuation { get; init; } = true;

    public int FilenameMax { get; init; } = 255;
    public int FullPathMax { get; init; } = 259;
    public List<string> DropOrder { get; init; } =
        ["videoCodec", "audioCodec", "frameRate", "resolution", "tags", "studioCode", "studio", "performers", "date"];

    /// <summary>
    /// These options with a length cap or a concurrency limit of zero or less replaced by its default, and
    /// without slashes in the texts that Renamer itself puts into a name.
    /// </summary>
    /// <remarks>
    /// Such a cap would cut every name to nothing. A small positive cap is the user's choice and stays. A limit
    /// of zero would stop the whole batch, and -1 would remove the limit. A slash would turn the part of the
    /// name before it into a folder.
    /// </remarks>
    public RenamerOptions WithUsableValues()
    {
        var defaults = new RenamerOptions();
        return this with
        {
            FilenameMax = FilenameMax > 0 ? FilenameMax : defaults.FilenameMax,
            FullPathMax = FullPathMax > 0 ? FullPathMax : defaults.FullPathMax,
            CrossVolumeConcurrency = CrossVolumeConcurrency > 0
                ? CrossVolumeConcurrency
                : defaults.CrossVolumeConcurrency,
            SameVolumeConcurrency = SameVolumeConcurrency > 0
                ? SameVolumeConcurrency
                : defaults.SameVolumeConcurrency,
            IllegalReplacement = WithoutSlashes(IllegalReplacement),
            SpaceReplacement = WithoutSlashes(SpaceReplacement),
            DuplicateSuffixFormat = WithoutSlashes(DuplicateSuffixFormat),
        };

        static string WithoutSlashes(string value) => value.Replace("/", "").Replace("\\", "");
    }

    /// <summary>
    /// Extensions of files that move along with an item when they share its exact name before the
    /// extension, besides the captions Cove tracks.
    /// </summary>
    /// <remarks>Compared without case and without one leading dot, and stored as the user typed them.</remarks>
    public List<string> AssociatedExtensions { get; init; } = [];

    /// <summary>Whether an item that is not marked organized is skipped.</summary>
    /// <remarks>No effect while <see cref="UnorganizedDestination"/> is set, which routes those items.</remarks>
    public bool OnlyOrganized { get; init; }

    /// <summary>Tokens, case-insensitive, that must have a value or the item is skipped.</summary>
    public List<string> RequiredFields { get; init; } = ["title"];

    /// <summary>
    /// Added before the extension when the target name is taken. <c>{n}</c> becomes a counter.
    /// </summary>
    public string DuplicateSuffixFormat { get; init; } = " ({n})";

    /// <summary>Whether a video or image is renamed again each time Cove reports it updated.</summary>
    public bool AutoRenamerOnUpdate { get; init; }

    /// <summary>Whether all spaces are removed from the <c>$studio</c> token's value.</summary>
    public bool SqueezeStudioNames { get; init; }

    /// <summary>Applied before the studio squeeze and the article strip.</summary>
    public List<FieldReplaceRule> FieldReplacers { get; init; } = [];

    /// <summary>Whether one leading article from <see cref="Articles"/> is removed from <c>$title</c>.</summary>
    public bool StripLeadingArticles { get; init; }

    /// <summary>
    /// Matched case-insensitively and only before a space, so <c>Theatre</c> is untouched.
    /// </summary>
    public List<string> Articles { get; init; } = ["The", "A", "An"];

    /// <summary>
    /// Whether a performer whose name occurs in <c>$title</c> as a whole word, in any case, is dropped.
    /// </summary>
    /// <remarks>Dropped before the max-count limit, so it frees a place for another performer.</remarks>
    public bool PreventTitlePerformer { get; init; }

    /// <summary>
    /// Whether equal neighboring folders in the rendered path, compared without case, become one.
    /// </summary>
    public bool PreventConsecutiveSegments { get; init; } = true;

    /// <summary>Whether <see cref="StudioDestinations"/> apply.</summary>
    /// <remarks>
    /// Null when the user never used the switch. The rules then apply, and the page shows the switch on when
    /// there are rules.
    /// </remarks>
    public bool? RouteByStudio { get; init; }

    /// <summary>Whether <see cref="TagDestinations"/> apply. Null as in <see cref="RouteByStudio"/>.</summary>
    public bool? RouteByTag { get; init; }

    /// <summary>Whether <see cref="PathDestinations"/> apply. Null as in <see cref="RouteByStudio"/>.</summary>
    public bool? RouteByPath { get; init; }

    /// <summary>Studio id to destination.</summary>
    public Dictionary<int, Destination> StudioDestinations { get; init; } = [];

    /// <summary>Tag id to destination.</summary>
    public Dictionary<int, Destination> TagDestinations { get; init; } = [];

    /// <summary>A kind with no entry is renamed and has no destination of its own.</summary>
    public Dictionary<RenamerFileKind, KindOptions?> Kinds { get; init; } = [];

    /// <remarks>
    /// An entry can be null: <c>{"Kinds":{"Text":null}}</c> is valid stored JSON and binds to a present key.
    /// </remarks>
    public bool IsKindEnabled(RenamerFileKind kind)
        => !Kinds.TryGetValue(kind, out var settings) || settings is null || settings.Enabled;

    /// <summary><c>null</c> when the global <see cref="FolderRoot"/> and template apply.</summary>
    public Destination? KindDestination(RenamerFileKind kind)
        => Kinds.TryGetValue(kind, out var settings) ? settings?.Destination : null;

    /// <summary>In user order, except that exact rules are tried before regex rules.</summary>
    public List<PathDestinationRule> PathDestinations { get; init; } = [];

    /// <summary>Excludes run before all routing, and the preview shows them as <c>SkipExcluded</c>.</summary>
    public List<int> ExcludeTagIds { get; init; } = [];

    /// <summary>A studio here also excludes the items of every studio below it.</summary>
    public List<int> ExcludeStudioIds { get; init; } = [];

    public List<ExcludeRule> ExcludePaths { get; init; } = [];

    /// <summary>Where items not marked organized go. <c>null</c> means they have no route.</summary>
    /// <remarks>
    /// Wins over the tag, studio and path rules and over <see cref="OnlyOrganized"/>. A present destination
    /// with both parts empty is still a route: it keeps the item where it is instead of skipping it.
    /// </remarks>
    public Destination? UnorganizedDestination { get; init; }

    /// <summary>Bytes that must stay free on each volume a cross-drive batch copies to.</summary>
    public long FreeSpaceHeadroomBytes { get; init; } = 1L << 30;

    /// <summary>The most cross-drive transfers at once.</summary>
    /// <remarks>
    /// A batch runs its pairs of drives one after another, so this is also the batch's peak. One by default,
    /// because two copies at once make a hard drive jump between them, and both together are then slower.
    /// </remarks>
    public int CrossVolumeConcurrency { get; init; } = 1;

    /// <summary>The most same-drive renames at once.</summary>
    /// <remarks>
    /// These need no extra space. The limit bounds the file moves, database scopes and events in flight.
    /// </remarks>
    public int SameVolumeConcurrency { get; init; } = 8;

    /// <summary>Save and load must share these, or a stored blob stops binding.</summary>
    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };
}
