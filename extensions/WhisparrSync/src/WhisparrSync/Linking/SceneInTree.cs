namespace WhisparrSync.Linking;

/// <summary>
/// Where one scene is to be registered, as Whisparr spells it. A null root leaves the run's one in
/// place. A null folder leaves Whisparr to derive the path from the root, for a scene with no
/// folder for links.
/// </summary>
internal sealed record EntityPlacement(string? RootFolderPath, string? EntityFolderPath)
{
    internal static EntityPlacement Nowhere { get; } = new(null, null);
}

/// <summary>
/// <c>HoldsALink</c> is false where no file of the scene could be linked into the folder.
/// </summary>
internal sealed record AddressedTree(
    string RootFolderPath, string EntityFolder, string OnInstance, bool HoldsALink);

// A null Addressed is a scene no folder was built for. The placement can still carry a root folder.
// Unread is a scene with no folder because Whisparr's answer about its path could not be read.
internal sealed record SceneInTree(EntityPlacement Placement, AddressedTree? Addressed, bool Unread)
{
    // The library path the scene is in, as Whisparr spells it, where no root folder reaches it.
    internal string? LibraryPathWithNoRootFolder { get; init; }

    internal static SceneInTree Nowhere { get; } = new(EntityPlacement.Nowhere, null, Unread: false);
}
