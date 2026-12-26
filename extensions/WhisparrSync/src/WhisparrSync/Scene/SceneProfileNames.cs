using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

// ReadDidNotComplete says the profile read established nothing, so the two names are absent for a
// reason that is not about the scene.
internal readonly record struct SceneProfileNames(
    string? ProfileName, string? CutoffName, bool ReadDidNotComplete)
{
    // A profile a readable list does not carry is an absence the list itself reported.
    internal static SceneProfileNames Of(WhisparrAnswer<OfferedQualityProfiles> profiles, int? qualityProfileId)
    {
        if (profiles.Value is not { } listed)
        {
            return new SceneProfileNames(null, null, ReadDidNotComplete: true);
        }

        var profile = listed.Offered.FirstOrDefault(held => held.Id == qualityProfileId);
        return new SceneProfileNames(
            string.IsNullOrWhiteSpace(profile?.Name) ? null : profile.Name,
            profile?.CutoffName,
            ReadDidNotComplete: false);
    }
}
