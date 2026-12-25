using WhisparrSync.Contracts;
using WhisparrSync.Scene;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Scene;

// Each case names its own raw answer. A builder composing the value under test would agree with
// itself whatever the projection did.
public sealed class SceneDetailProjectorTests
{
    private const string HeldWithAFile =
        """
        [{"id":41,"stashId":"9b6a0f8e-5f2c-4a1d-8b7e-2c3d4e5f6a7b","monitored":true,"hasFile":true,
          "qualityProfileId":6,
          "movieFile":{"id":9,"quality":{"quality":{"id":7,"name":"WEBDL-1080p"},"revision":{"version":1}}}}]
        """;

    private const string HeldWithNoFile =
        """
        [{"id":41,"stashId":"9b6a0f8e-5f2c-4a1d-8b7e-2c3d4e5f6a7b","monitored":true,"hasFile":false,
          "qualityProfileId":6}]
        """;

    private const string UnmonitoredWithNoFile =
        """
        [{"id":41,"stashId":"9b6a0f8e-5f2c-4a1d-8b7e-2c3d4e5f6a7b","monitored":false,"hasFile":false,
          "qualityProfileId":6}]
        """;

    private const string HeldWithNoFileFlag =
        """
        [{"id":41,"stashId":"9b6a0f8e-5f2c-4a1d-8b7e-2c3d4e5f6a7b","monitored":true,
          "qualityProfileId":6}]
        """;

    // Whisparr's per-scene route answers an empty array for a scene it holds no entry for.
    private const string NotHeld = "[]";

    private const string ProfileWithALeafCutoff =
        """
        [{"id":6,"name":"HD-1080p","cutoff":7,"upgradeAllowed":true,
          "items":[{"quality":{"id":4,"name":"HDTV-720p"},"items":[],"allowed":true},
                   {"quality":{"id":7,"name":"WEBDL-1080p"},"items":[],"allowed":true}]}]
        """;

    private const string ProfileWithAGroupCutoff =
        """
        [{"id":6,"name":"HD-1080p","cutoff":1000,"upgradeAllowed":true,
          "items":[{"id":1000,"name":"WEB 1080p","allowed":true,
                    "items":[{"quality":{"id":7,"name":"WEBDL-1080p"},"items":[],"allowed":true},
                             {"quality":{"id":8,"name":"WEBRip-1080p"},"items":[],"allowed":true}]}]}]
        """;

    private const string ProfileThatAllowsNoUpgrades =
        """
        [{"id":6,"name":"HD-1080p","cutoff":7,"upgradeAllowed":false,
          "items":[{"quality":{"id":7,"name":"WEBDL-1080p"},"items":[],"allowed":true}]}]
        """;

    private const string ProfileWhoseCutoffNamesNothing =
        """
        [{"id":6,"name":"HD-1080p","cutoff":99,"upgradeAllowed":true,
          "items":[{"quality":{"id":7,"name":"WEBDL-1080p"},"items":[],"allowed":true}]}]
        """;

    [Fact]
    public void ASceneWithNoFileNamesNoQuality()
    {
        var view = SceneDetailProjector.Project(
            Json(HeldWithNoFile), Json(ProfileWithALeafCutoff), excluded: false, coveHoldsAFile: false);

        Assert.Null(view.QualityName);
        Assert.Equal(WhisparrEntityState.Monitored, view.State);
    }

    [Theory]
    [InlineData(HeldWithNoFile, true, true)]
    [InlineData(UnmonitoredWithNoFile, true, true)]
    [InlineData(HeldWithNoFile, false, false)]
    [InlineData(HeldWithAFile, true, false)]
    [InlineData(NotHeld, true, false)]
    [InlineData(HeldWithNoFileFlag, true, false)]
    public void AFileCoveHoldsIsReportedMissingFromWhisparrOnlyOnAnEntryWithNoFile(
        string scene, bool coveHoldsAFile, bool reported)
    {
        var view = SceneDetailProjector.Project(
            Json(scene), Json(ProfileWithALeafCutoff), excluded: false, coveHoldsAFile);

        Assert.Equal(reported, view.CoveFileNotInWhisparr);
    }

    // The scene row carries no exclusion member, so the caller's value is the only source. Both
    // directions are asserted, because a projection answering a constant would agree with one.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheExclusionTheCallerEstablishedIsWhatIsReported(bool excluded)
    {
        var view = SceneDetailProjector.Project(
            Json(HeldWithAFile), Json(ProfileWithALeafCutoff), excluded, coveHoldsAFile: false);

        Assert.Equal(
            excluded ? WhisparrEntityState.Excluded : WhisparrEntityState.Monitored, view.State);
    }

    [Fact]
    public void ASceneTheInstanceDoesNotHoldNamesNoProfileAndNoCutoff()
    {
        var view = SceneDetailProjector.Project(
            Json(NotHeld), Json(ProfileWithALeafCutoff), excluded: false, coveHoldsAFile: false);

        Assert.Equal(SceneRefusalKind.None, view.Refusal);
        Assert.Equal(WhisparrEntityState.NotAdded, view.State);
        Assert.Null(view.QualityProfileName);
        Assert.Null(view.CutoffName);
        Assert.False(view.ProfileReadDidNotComplete);
    }

    // A read that established nothing is not a scene with no facts.
    [Fact]
    public void ASceneReadTheInstanceDeclinedIsReportedAsAFailedRead()
    {
        var view = SceneDetailProjector.Project(
            RecordingWhisparrClient.Json(500, "nope"),
            Json(ProfileWithALeafCutoff),
            excluded: false, coveHoldsAFile: false);

        Assert.Equal(SceneRefusalKind.DidNotReachWhisparr, view.Refusal);
        Assert.Equal(WhisparrEntityState.StatusUnknown, view.State);
    }

    // An answer that will not parse establishes as little as one the instance declined.
    [Fact]
    public void ASceneAnswerThatWillNotParseIsReportedAsAFailedRead()
    {
        var view = SceneDetailProjector.Project(
            Json("{not json"), Json(ProfileWithALeafCutoff), excluded: false, coveHoldsAFile: false);

        Assert.Equal(SceneRefusalKind.DidNotReachWhisparr, view.Refusal);
        Assert.Equal(WhisparrEntityState.StatusUnknown, view.State);
    }

    // A cutoff is an id on the profile, and a group is one of the things that id can name. A profile
    // that allows no upgrades still carries the id, and its cutoff is not named. The scene's own
    // quality comes off the file rather than off the profile, so it reads the same on every row.
    [Theory]
    [InlineData(ProfileWithALeafCutoff, "WEBDL-1080p")]
    [InlineData(ProfileWithAGroupCutoff, "WEB 1080p")]
    [InlineData(ProfileThatAllowsNoUpgrades, null)]
    [InlineData(ProfileWhoseCutoffNamesNothing, null)]
    public void TheProfileTheSceneNamesCarriesItsOwnNameAndTheQualityItsCutoffResolvesTo(
        string profile, string? cutoffName)
    {
        var view = SceneDetailProjector.Project(
            Json(HeldWithAFile), Json(profile), excluded: false, coveHoldsAFile: false);

        Assert.Equal("WEBDL-1080p", view.QualityName);
        Assert.Equal(WhisparrEntityState.Monitored, view.State);
        Assert.Equal("HD-1080p", view.QualityProfileName);
        Assert.Equal(cutoffName, view.CutoffName);
        Assert.False(view.ProfileReadDidNotComplete);
    }

    // An unreadable answer establishes as little as no answer, so both report the same way.
    // Reporting the profile as absent would state contents no read ever reached.
    [Fact]
    public void AProfileReadThatEstablishedNothingKeepsTheSceneFactsAndReportsItself()
    {
        var noAnswer = SceneDetailProjector.Project(Json(HeldWithAFile), null, excluded: false, coveHoldsAFile: false);

        Assert.True(noAnswer.ProfileReadDidNotComplete);
        Assert.Equal(WhisparrEntityState.Monitored, noAnswer.State);
        Assert.Equal("WEBDL-1080p", noAnswer.QualityName);
        Assert.Null(noAnswer.QualityProfileName);
        Assert.Null(noAnswer.CutoffName);

        var declined = SceneDetailProjector.Project(
            Json(HeldWithAFile),
            RecordingWhisparrClient.Json(500, "nope"),
            excluded: false, coveHoldsAFile: false);

        Assert.True(declined.ProfileReadDidNotComplete);
        Assert.Equal("WEBDL-1080p", declined.QualityName);
        Assert.Null(declined.QualityProfileName);
    }

    private static WhisparrResponse Json(string body) => RecordingWhisparrClient.Json(200, body);
}
