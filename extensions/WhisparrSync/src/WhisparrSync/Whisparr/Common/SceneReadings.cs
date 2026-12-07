namespace WhisparrSync.Whisparr;

/// <summary>One file a reading is asked about: where it is, and the entry it belongs to.</summary>
public readonly record struct OwnedFilePlacement(string Path, int EntityId);

/// <summary>
/// Which of a set of scenes an instance holds, and which of those it records no file against.
/// </summary>
/// <remarks>
/// <c>WithNoFileRecorded</c> is a subset of <c>Held</c>: an instance holding no row for a scene
/// records nothing against it either, and reporting that scene in both sets would count it twice.
/// Each caller's own spelling of an identifier is what is answered back in both sets.
/// </remarks>
public sealed record ScenesHeld(
    IReadOnlySet<string> Held, IReadOnlySet<string> WithNoFileRecorded);

/// <summary>Which of the scenes asked about the instance's list excludes, and whether it was read.</summary>
/// <remarks>
/// A list that did not arrive whole is held apart from one naming no exclusion. The two are
/// different facts: the first states nothing about the instance, the second is the instance stating
/// an absence. A caller that folded them together would render an unread list as an authoritative
/// "not excluded" on every scene it asked about.
/// </remarks>
public sealed record SceneExclusionReading(bool ReadCompleted, IReadOnlySet<string> Excluded)
{
    /// <summary>No whole answer arrived, so nothing about the instance was established.</summary>
    public static SceneExclusionReading DidNotComplete { get; }
        = new(false, new HashSet<string>(StringComparer.Ordinal));

    /// <summary>The list was read, and excludes the scenes named.</summary>
    public static SceneExclusionReading Naming(IReadOnlySet<string> excluded) => new(true, excluded);
}

/// <summary>What one exclusion-list read established about one scene.</summary>
/// <remarks>
/// A false read-completed flag claims nothing about the instance. The exclusion id is the exclusion
/// row's own identifier, null where the list named no exclusion for the scene.
/// </remarks>
public sealed record SceneExclusionLookup(bool ReadCompleted, int? ExclusionId)
{
    /// <summary>No whole answer arrived, so nothing about the instance was established.</summary>
    public static SceneExclusionLookup DidNotComplete { get; } = new(false, null);

    /// <summary>The list was read and names no exclusion for the scene.</summary>
    public static SceneExclusionLookup NamesNoExclusion { get; } = new(true, null);

    public static SceneExclusionLookup At(int exclusionId) => new(true, exclusionId);
}
