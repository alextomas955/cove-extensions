using Renamer.Planner;

namespace Renamer.Execution;

public enum MoveOutcome
{
    Moved,

    // An IO error with nothing at the target. Usually the source is in use, but a full disk, a lost share and a
    // path that is too long look the same.
    Locked,

    PermissionDenied,

    // The copy did not match its source and was deleted.
    VerifyFailed,

    Cancelled,

    TargetExists,
}

public static class MoveOutcomeClassifier
{
    public static RenamerStatus StatusFor(MoveOutcome outcome) => outcome switch
    {
        MoveOutcome.Locked => RenamerStatus.SkipLocked,
        MoveOutcome.TargetExists => RenamerStatus.SkipCollision,
        MoveOutcome.PermissionDenied => RenamerStatus.SkipPermissionDenied,
        MoveOutcome.VerifyFailed => RenamerStatus.SkipVerifyFailed,
        MoveOutcome.Cancelled => RenamerStatus.SkipCancelled,
        MoveOutcome.Moved => throw new ArgumentOutOfRangeException(
            nameof(outcome), outcome,
            "A move that succeeded takes the planner's own status; ask only about one that did not happen."),
    };
}
