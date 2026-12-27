namespace WhisparrSync.Whisparr;

/// <summary>
/// <c>ExclusionId</c> is the exclusion row's own identifier, null where the list named none for the
/// scene. <c>ByDateGate</c> is an exclusion Whisparr made itself, for a scene released before the
/// date a studio or performer is monitored from.
/// </summary>
internal sealed record SceneExclusionLookup(int? ExclusionId, bool ByDateGate = false)
{
    internal static SceneExclusionLookup None { get; } = new(ExclusionId: null);

    internal bool ByAPerson => ExclusionId is not null && !ByDateGate;
}
