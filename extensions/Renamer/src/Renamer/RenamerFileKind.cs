using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace Renamer;

/// <remarks>
/// The values are the scan's walk order and a stored <c>ScanCursor</c> resumes by them, so never
/// renumber them. A switch over this type has no discard arm, so a new kind fails the build where it is
/// not handled.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum RenamerFileKind
{
    Video = 0,
    Image = 1,
    Audio = 2,
    Text = 4,
}

// The scan, the pager, the whole-library rename and the tests all read this one set.
public static class RenamableKinds
{
    // The order every whole-library path walks.
    public static readonly ImmutableArray<RenamerFileKind> All =
        [RenamerFileKind.Video, RenamerFileKind.Image, RenamerFileKind.Audio, RenamerFileKind.Text];
}
