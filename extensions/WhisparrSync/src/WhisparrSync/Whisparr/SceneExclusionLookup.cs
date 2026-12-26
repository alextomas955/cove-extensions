namespace WhisparrSync.Whisparr;

/// <summary>The exclusion an instance's list names for one scene.</summary>
/// <remarks>
/// The exclusion id is the exclusion row's own identifier, null where the list named no exclusion for
/// the scene. By date gate is an exclusion Whisparr made itself, for a scene released before the date a
/// studio or performer is monitored from.
/// </remarks>
internal sealed record SceneExclusionLookup(int? ExclusionId, bool ByDateGate = false)
{
    internal static SceneExclusionLookup None { get; } = new(ExclusionId: null);

    internal bool ByAPerson => ExclusionId is not null && !ByDateGate;
}
