namespace WhisparrSync.Scene;

/// <summary>What came of one search command.</summary>
internal enum SceneSearchOutcome
{
    Confirmed,

    // The instance took the command, and the read of it did not confirm it.
    Unconfirmed,
    DidNotReach,
    Declined,
    NoEntry,
}
