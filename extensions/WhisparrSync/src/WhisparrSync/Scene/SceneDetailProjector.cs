using WhisparrSync.Contracts;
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
    // which the caller read.
    internal static SceneDetailView Project(
        WhisparrResponse scene, WhisparrResponse? profiles, bool excluded)
    {
        var row = SceneRowProjector.ReadRow(scene);
        if (row.State == MissingSceneState.StatusUnknown)
        {
            return new SceneDetailView(
                SceneRefusalKind.DidNotReachWhisparr,
                Excluded: false,
                Present: null,
                Monitored: null,
                QualityName: null,
                QualityProfileName: null,
                CutoffName: null,
                ProfileReadDidNotComplete: false,
                Source: null);
        }

        var named = SceneCutoffProjector.Project(profiles, row.QualityProfileId);

        return new SceneDetailView(
            SceneRefusalKind.None,
            Excluded: excluded,
            Present: PresenceIn(row.State),
            Monitored: MonitoringIn(row.State),
            QualityName: row.QualityName,
            QualityProfileName: named.ProfileName,
            CutoffName: named.CutoffName,
            ProfileReadDidNotComplete: named.ReadDidNotComplete,
            Source: null);
    }

    private static bool? PresenceIn(MissingSceneState state)
        => state switch
        {
            MissingSceneState.NotAdded => false,
            MissingSceneState.StatusUnknown => null,
            _ => true,
        };

    // An entry the instance holds no record of is not an unmonitored one, so an absence answers
    // null. A false would read as a fact about a scene the instance never named.
    private static bool? MonitoringIn(MissingSceneState state)
        => state switch
        {
            MissingSceneState.Monitored => true,
            MissingSceneState.Unmonitored => false,
            _ => null,
        };
}
