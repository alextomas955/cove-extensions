using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

public sealed class ScopeInForceTests
{
    private const string WithADate = "whisparr-v5-5.0.0.320-studio-resource.json";

    private const string WithNoDate = "whisparr-v5-5.0.0.320-studio-read-after-date-absent.json";

    // Both are recorded answers. Whisparr spells the absent date as a member that holds null.
    [Theory]
    [InlineData(WhisparrEntityKind.Studio, true, WithADate, MonitorScope.FutureScenes)]
    [InlineData(WhisparrEntityKind.Studio, true, WithNoDate, MonitorScope.AllScenes)]
    [InlineData(WhisparrEntityKind.Studio, false, WithADate, null)]
    [InlineData(WhisparrEntityKind.Studio, false, WithNoDate, null)]
    [InlineData(WhisparrEntityKind.Performer, true, WithADate, null)]
    [InlineData(WhisparrEntityKind.Performer, true, WithNoDate, null)]
    public void OnlyAMonitoredStudioHasAScopeAndItsDateSaysWhich(
        WhisparrEntityKind kind, bool monitored, string answer, MonitorScope? scope)
    {
        var recorded = JsonNode.Parse(ProbeFixtures.Read(answer))!;
        recorded["monitored"] = monitored;

        Assert.Equal(scope, EntityOnInstance.In(kind, recorded.ToJsonString()).ScopeInForce);
    }

    [Theory]
    [InlineData("""{"id":1,"monitored":true}""", MonitorScope.AllScenes)]
    [InlineData("", null)]
    [InlineData("not json at all", null)]
    [InlineData("[]", null)]
    [InlineData("\"a string\"", null)]
    public void AnAnswerThatIsNoStudioHasNoScopeAndOneThatNamesNoDateHasTheWiderOne(
        string answer, MonitorScope? scope)
        => Assert.Equal(scope, EntityOnInstance.In(WhisparrEntityKind.Studio, answer).ScopeInForce);
}
