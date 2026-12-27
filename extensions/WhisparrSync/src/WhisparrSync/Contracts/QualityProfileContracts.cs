namespace WhisparrSync.Contracts;

/// <summary>
/// <c>Address</c> is the Whisparr the profiles belong to. A save sends it back, so a profile chosen
/// in one Whisparr is never stored for another. A null <c>QualityProfiles</c> is a list that was
/// not read, not an empty one. <c>DefaultQualityProfileId</c> is what an add uses where the
/// settings store no choice.
/// </summary>
public sealed record QualityProfilesView(
    string? Address,
    IReadOnlyList<QualityProfileChoice>? QualityProfiles,
    int? DefaultQualityProfileId);

public sealed record QualityProfileChoice(int Id, string Name);
