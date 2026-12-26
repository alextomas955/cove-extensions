namespace WhisparrSync.Contracts;

/// <summary>The quality profiles an add can name in the connected Whisparr.</summary>
/// <remarks>
/// <c>Address</c> is the Whisparr the profiles belong to, and null where none is connected. A save of
/// a choice sends it back, so a profile chosen in one Whisparr is never stored for another.
/// <para>
/// <c>QualityProfiles</c> is in the order Whisparr answered it. Null is a list that was not read,
/// which is not the same as an instance holding none.
/// </para>
/// <para>
/// <c>DefaultQualityProfileId</c> is what an add names where the settings store no choice. It is null
/// where the list offers nothing an add can name.
/// </para>
/// </remarks>
public sealed record QualityProfilesView(
    string? Address,
    IReadOnlyList<QualityProfileChoice>? QualityProfiles,
    int? DefaultQualityProfileId);

/// <summary>One quality profile in Whisparr.</summary>
public sealed record QualityProfileChoice(int Id, string Name);
