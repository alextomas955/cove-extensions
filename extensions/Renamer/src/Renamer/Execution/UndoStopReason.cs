namespace Renamer.Execution;

// Decides whether a journal row is kept for another try, so UnexpectedError, which keeps it, must stay the
// zero value.
public enum UndoStopReason
{
    UnexpectedError = 0,

    FileNoLongerInLibrary,

    // It is gone, or its drive is not connected.
    OriginalDirectoryUnavailable,

    OriginalLocationOccupied,

    ReverseMoveLockedOrTargetExists,

    ReverseMovePermissionDenied,

    ReverseMoveVerifyFailed,

    ReverseMoveCancelled,

    RestoredPathMismatch,

    DatabaseSaveFailed,
}

// Only a file that left the library can never be restored. Everything else can be put right, and deleting its
// row would take away the user's only way back.
public static class UndoTerminalClassifier
{
    public static bool IsTerminal(UndoStopReason reason) => reason == UndoStopReason.FileNoLongerInLibrary;
}
