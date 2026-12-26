using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

// The state comes off the same row read the catalogue surface uses, so the two surfaces cannot
// disagree about one scene.
internal static class SceneDetailProjector
{
    // A profile read that gave no list is reported as one that did not complete, and removes no scene
    // fact. The excluded flag is passed in because
    // the scene's row carries no exclusion member: that is only on the instance's exclusion list,
    // which the caller read. An absent hasFile flag claims no missing file.
    internal static SceneDetailView Project(
        SceneOnInstance row, WhisparrAnswer<OfferedQualityProfiles> profiles, bool excluded, bool coveHoldsAFile)
    {
        var named = SceneProfileNames.Of(profiles, row.QualityProfileId);

        return new SceneDetailView(
            SceneRefusalKind.None,
            EntityStateProjector.StateOf(excluded, row.State),
            QualityName: row.QualityName,
            QualityProfileName: named.ProfileName,
            CutoffName: named.CutoffName,
            ProfileReadDidNotComplete: named.ReadDidNotComplete,
            Source: null,
            CoveFileNotInWhisparr: coveHoldsAFile
                && row.State is MissingSceneState.Monitored or MissingSceneState.Unmonitored
                && row.HasFile is false);
    }
}
