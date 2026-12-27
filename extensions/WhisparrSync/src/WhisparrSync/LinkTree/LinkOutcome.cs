namespace WhisparrSync.LinkTree;

/// <summary>What came of asking for a second name for a file.</summary>
internal enum LinkOutcome
{
    /// <summary>The new name is there and names the same file.</summary>
    Linked,

    /// <summary>Something already holds the new name, and it was left as it was.</summary>
    NameAlreadyThere,

    /// <summary>There is no file at the path the new name was to be made for.</summary>
    SourceNotThere,

    /// <summary>
    /// The two paths are on separate devices, where no second name for one file can exist.
    /// </summary>
    /// <remarks>
    /// Its own outcome because the alternative a caller reaches for is a copy, which is a second
    /// set of the bytes rather than a second name for them.
    /// </remarks>
    OnAnotherDevice,

    /// <summary>The platform refused, and no name was made.</summary>
    Refused,
}
