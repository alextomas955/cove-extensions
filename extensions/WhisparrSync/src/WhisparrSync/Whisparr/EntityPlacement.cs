namespace WhisparrSync.Whisparr;

/// <summary>Where one entity is to be registered on the instance.</summary>
/// <remarks>
/// Both members are the instance's own spelling. A null root leaves the run-wide one in place, and
/// a null folder leaves the instance to derive the path from the root, which is what an entity this
/// product built no folder for gets.
/// </remarks>
internal sealed record EntityPlacement(string? RootFolderPath, string? EntityFolderPath)
{
    /// <summary>
    /// Whether the chosen root folder is the one an add here would name, and the instance no longer
    /// has it.
    /// </summary>
    /// <remarks>The root is then still one the instance has, for a scene that needs no add.</remarks>
    internal bool WantsTheRootFolderThatIsGone { get; init; }

    /// <summary>Nothing settled, so the add carries the run-wide values.</summary>
    internal static EntityPlacement Nowhere { get; } = new(null, null);
}
