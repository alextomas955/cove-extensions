using WhisparrSync.Contracts;
using WhisparrSync.Library;
using WhisparrSync.Missing;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Scene;

// The state comes off the same row read the catalogue surface uses, so the two surfaces cannot
// disagree about one scene. A read that established nothing is classified here, on that same row,
// rather than reaching the browser as a scene with no facts.
internal static class SceneDetailProjector
{
    // A null profiles answer and one that cannot be read are both reported as a profile read that
    // did not complete, and neither removes a scene fact. The excluded flag is passed in because
    // the scene's row carries no exclusion member: that is only on the instance's exclusion list,
    // which the caller read. An absent hasFile flag claims no missing file.
    internal static SceneDetailView Project(
        WhisparrResponse scene, WhisparrResponse? profiles, bool excluded, bool coveHoldsAFile)
    {
        var row = SceneRowProjector.ReadRow(scene);
        if (row.State == MissingSceneState.StatusUnknown)
        {
            return new SceneDetailView(
                SceneRefusalKind.DidNotReachWhisparr,
                WhisparrEntityState.StatusUnknown,
                QualityName: null,
                QualityProfileName: null,
                CutoffName: null,
                ProfileReadDidNotComplete: false,
                Source: null,
                CoveFileNotInWhisparr: false);
        }

        var named = SceneCutoffProjector.Project(profiles, row.QualityProfileId);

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
