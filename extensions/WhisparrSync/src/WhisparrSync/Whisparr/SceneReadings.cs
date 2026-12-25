namespace WhisparrSync.Whisparr;

/// <summary>Which of the scenes asked about the instance's list excludes, and whether it was read.</summary>
/// <remarks>
/// A list that did not arrive whole is held apart from one naming no exclusion. The two are
/// different facts: the first states nothing about the instance, the second is the instance stating
/// an absence. A caller that folded them together would render an unread list as an authoritative
/// "not excluded" on every scene it asked about.
/// </remarks>
public sealed record SceneExclusionReading(bool ReadCompleted, IReadOnlySet<string> Excluded)
{
    /// <summary>Whether a read that did not complete got an answer, so the instance is running.</summary>
    public bool InstanceAnswered { get; init; }

    /// <summary>No whole answer arrived, so nothing about the instance was established.</summary>
    public static SceneExclusionReading DidNotComplete { get; }
        = new(false, new HashSet<string>(StringComparer.Ordinal));

    /// <summary>The instance answered with a refusal, or with something that is no exclusion list.</summary>
    public static SceneExclusionReading Refused { get; }
        = DidNotComplete with { InstanceAnswered = true };

    /// <summary>The list was read, and excludes the scenes named.</summary>
    public static SceneExclusionReading Naming(IReadOnlySet<string> excluded) => new(true, excluded);
}

/// <summary>What one exclusion-list read established about one scene.</summary>
/// <remarks>
/// A false read-completed flag claims nothing about the instance. The exclusion id is the exclusion
/// row's own identifier, null where the list named no exclusion for the scene. By date gate is an
/// exclusion Whisparr made itself, for a scene released before the date a studio or performer is
/// monitored from.
/// </remarks>
public sealed record SceneExclusionLookup(bool ReadCompleted, int? ExclusionId, bool ByDateGate = false)
{
    /// <summary>No whole answer arrived, so nothing about the instance was established.</summary>
    public static SceneExclusionLookup DidNotComplete { get; } = new(false, null);

    /// <summary>The list was read and names no exclusion for the scene.</summary>
    public static SceneExclusionLookup NamesNoExclusion { get; } = new(true, null);

    public static SceneExclusionLookup At(int exclusionId, bool byDateGate = false)
        => new(true, exclusionId, byDateGate);
}
