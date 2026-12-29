using WhisparrSync.Adding;

namespace WhisparrSync.Tests.Adding;

public sealed class UnsettledSceneWritesTests
{
    private const string Here = "http://whisparr:6969/";

    private readonly UnsettledSceneWrites _writes = new();

    [Fact]
    public void AWriteOfTheSameValueLeavesAnOlderOne()
    {
        var older = Begin(monitored: true);
        var newer = Begin(monitored: true);

        _writes.End(Here, newer);

        Assert.True(_writes.IsStillAsked(Here, older));
    }

    [Fact]
    public void AWriteOfAnotherValueReplacesEveryOlderOne()
    {
        var first = Begin(monitored: true);
        var second = Begin(monitored: true);
        var newer = Begin(monitored: false);

        _writes.End(Here, second);

        Assert.False(_writes.IsStillAsked(Here, first));
        Assert.True(_writes.IsStillAsked(Here, newer));
    }

    // Each Whisparr numbers its own scenes.
    [Fact]
    public void AWriteToAnotherWhisparrOrOfAnotherSettingReplacesNothing()
    {
        var write = Begin(monitored: true);
        _writes.Begin("http://other:6969/", new SceneWrite(1, "a", SceneSetting.Monitored(false)));
        _writes.Begin(Here, new SceneWrite(1, "a", SceneSetting.QualityProfile(4)));

        Assert.True(_writes.IsStillAsked(Here, write));
    }

    // A run reads the scenes once, and the user can press on one of them before the run comes to it.
    [Fact]
    public void ARunWithdrawsNoWriteThatBeganAfterItReadTheScenes()
    {
        var before = _writes.Begun;
        var write = Begin(monitored: true);

        _writes.Withdraw(Here, 1, SceneSetting.Monitored(false), before);
        Assert.True(_writes.IsStillAsked(Here, write));

        _writes.Withdraw(Here, 1, SceneSetting.Monitored(false), _writes.Begun);
        Assert.False(_writes.IsStillAsked(Here, write));
    }

    private SceneWrite Begin(bool monitored)
    {
        var write = new SceneWrite(1, "a", SceneSetting.Monitored(monitored));
        _writes.Begin(Here, write);
        return write;
    }
}
