using System.Text.Json.Serialization;

namespace WhisparrSync.Contracts;

/// <summary>
/// <c>Address</c> is the Whisparr the profiles belong to. A save sends it back, so a profile chosen
/// in one Whisparr is never stored for another. A null <c>QualityProfiles</c> is a list that was
/// not read, not an empty one. <c>DefaultQualityProfileId</c> is what an add uses where the
/// settings store no choice.
/// </summary>
public sealed record QualityProfilesView(
    string? Address,
    IReadOnlyList<QualityProfileOffer>? QualityProfiles,
    int? DefaultQualityProfileId);

/// <summary>
/// <c>CutoffName</c> is the quality the profile stops taking better files at, and null where the
/// profile allows no upgrades.
/// </summary>
public sealed record QualityProfileOffer(int Id, string Name, string? CutoffName);

public sealed record QualityProfileChoice(int Id, string Name);

/// <summary>The route names what is changed. The id is Whisparr's own.</summary>
public sealed record QualityProfileChangeRequest([property: JsonRequired] int QualityProfileId);

public sealed record QualityProfileChangeResult(Refusal Refusal);
