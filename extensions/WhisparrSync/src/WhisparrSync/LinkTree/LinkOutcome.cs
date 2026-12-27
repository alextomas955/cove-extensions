namespace WhisparrSync.LinkTree;

internal enum LinkOutcome
{
    Linked,

    NameAlreadyThere,

    SourceNotThere,

    /// <summary>One file cannot have names on two devices. Never answer this with a copy.</summary>
    OnAnotherDevice,

    Refused,
}
