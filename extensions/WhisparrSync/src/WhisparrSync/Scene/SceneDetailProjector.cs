using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

// ReadDidNotComplete says the profile read established nothing, so the two names are absent for a
// reason that is not about the scene.
internal readonly record struct SceneProfileNames(
    string? ProfileName, string? CutoffName, bool ReadDidNotComplete)
{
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

internal static class SceneDetailProjector
{
    // The excluded flag is passed in because the scene's row does not say it: that is only on
    // Whisparr's exclusion list. An absent hasFile flag claims no missing file.
    internal static SceneDetailView Project(
        SceneOnInstance row, WhisparrAnswer<OfferedQualityProfiles> profiles, bool excluded, bool coveHoldsAFile)
    {
        var named = SceneProfileNames.Of(profiles, row.QualityProfileId);

        return new SceneDetailView(
            RefusalKind.None,
            excluded ? WhisparrEntityState.Excluded : row.State,
            QualityName: row.QualityName,
            QualityProfileName: named.ProfileName,
            CutoffName: named.CutoffName,
            ProfileReadDidNotComplete: named.ReadDidNotComplete,
            Source: null,
            CoveFileNotInWhisparr: coveHoldsAFile
                && row.State is WhisparrEntityState.Monitored or WhisparrEntityState.Unmonitored
                && row.HasFile is false,
            Downloads: [],
            QualityProfileId: row.QualityProfileId,
            FileFitsScene: row.FileFitsScene);
    }
}
