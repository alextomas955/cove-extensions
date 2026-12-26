namespace WhisparrSync.Linking;

/// <summary>What came of asking to remove one name.</summary>
internal enum NameRemoval
{
    /// <summary>The name is gone.</summary>
    Removed,

    /// <summary>Nothing held the name.</summary>
    NotThere,

    /// <summary>The name is still there: it lies outside the tree, or the platform refused.</summary>
    Refused,
}
