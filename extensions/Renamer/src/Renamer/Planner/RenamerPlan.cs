using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace Renamer.Planner;

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum RenamerStatus
{
    Rename,

    Move,

    NoOp,

    SkipCollision,

    // A required field is empty. The stored summary of the last scan holds this name, so do not rename it.
    SkipGated,

    SkipNotOrganized,

    SkipKindOff,

    SkipExcluded,

    // A source-path regex timed out on the item's folder, so whether the rule applies is unknown.
    SkipRuleTimedOut,

    SkipLocked,

    SkipMissingSource,

    // Free space on the destination fell below the headroom while the batch ran.
    SkipNoSpace,

    // The database save failed after the move, and the file was moved back.
    Failed,

    // The file is under none of Cove's library paths, and the destination is measured from one.
    SkipUnanchored,

    // The chosen root is no longer a library path in Cove, or is not on disk now. Never sent to the default
    // destination instead: a change in Cove's settings would then move files in bulk.
    SkipRootMissing,

    // The rendered folder is not relative or leaves its root.
    SkipNotAllowed,

    // The full path is longer than RenamerOptions.FullPathMax.
    SkipTooLong,

    SkipPermissionDenied,

    // The copy did not match its source and was deleted; the source is untouched.
    SkipVerifyFailed,

    // Cove shut down during the move; the source is untouched.
    SkipCancelled,
}

// Paths use forward slashes. NewFullPath is the old path for a skip or a no-op, except a collision, which
// names the taken path. Reason is null for a rename or a move. The members after it are set only for a
// rename or a move, because a plan that changes nothing must write nothing. UnnumberedBasename is the name
// before a number was added, so that the executor can try another number. CaptionMoves holds the captions that
// go with the file.
public sealed record RenamerPlanItem(
    int FileId,
    string OldFullPath,
    string NewFullPath,
    RenamerStatus Status,
    string NewBasename,
    string TargetFolderPath,
    string? Reason = null,
    bool Suffixed = false,
    bool Sanitized = false,
    string? DerivedTitle = null,
    string? UnnumberedBasename = null,
    IReadOnlyList<(string From, string To)>? CaptionMoves = null);

// One item per file, in file order.
public sealed record RenamerPlan(
    int EntityId,
    RenamerFileKind Kind,
    IReadOnlyList<RenamerPlanItem> Items);
