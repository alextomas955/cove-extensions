namespace WhisparrSync.LinkTree;

/// <summary>What asking for a folder left on disk.</summary>
internal enum FolderEnsured
{
    /// <summary>No folder is there, so nothing can be placed in it.</summary>
    NotThere,

    /// <summary>The folder was not there and is now.</summary>
    Created,

    /// <summary>The folder was there before it was asked for.</summary>
    AlreadyThere,
}
