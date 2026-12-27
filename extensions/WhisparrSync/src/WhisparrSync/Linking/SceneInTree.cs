namespace WhisparrSync.Linking;

/// <summary>Where one scene is to be registered on the instance.</summary>
/// <remarks>
/// Both members are the instance's own spelling. A null root leaves the run-wide one in place, and
/// a null folder leaves the instance to derive the path from the root, which is what a scene this
/// product built no folder for gets.
/// </remarks>
internal sealed record EntityPlacement(string? RootFolderPath, string? EntityFolderPath)
{
    /// <summary>Nothing settled, so the add carries the run-wide values.</summary>
    internal static EntityPlacement Nowhere { get; } = new(null, null);
}

/// <summary>One scene's folder for links, as Cove and Whisparr each spell it.</summary>
/// <remarks><c>HoldsALink</c> is false where no file of the scene could be linked into it.</remarks>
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
