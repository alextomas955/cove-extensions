using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// The two studio-read documents are inputs captured from the instance, and every expected value is
// written out by hand: one computed from the projection under test would agree with it whatever
// either said. Nothing here reads the date gate's value, only whether the member is there.
public sealed class ScopeInForceTests
{
    private const string DateGateSetFixture = "whisparr-v5-5.0.0.320-studio-read-after-date-set.json";
    private const string DateGateAbsentFixture =
        "whisparr-v5-5.0.0.320-studio-read-after-date-absent.json";

    // A held studio body carrying the gate, in the spelling the read answered it in.
    private static string DateGateSet => ProbeFixtures.Read(DateGateSetFixture);

    // The same studio added without the gate, which the instance answers as a null member.
    private static string DateGateAbsent => ProbeFixtures.Read(DateGateAbsentFixture);

    public static TheoryData<string?> BodiesThatReportNothing
    {
        get
        {
            TheoryData<string?> bodies = [];
            foreach (var body in new string?[]
                     { null, "", "   ", "not json at all", "[]", "\"a string\"", "123" })
            {
                bodies.Add(body);
            }

            return bodies;
        }
    }

    [Fact]
    public void AHeldStudioCarryingTheDateGateIsMonitoredAtTheNarrowerScope()
    {
        Assert.Equal(
            MonitorScope.FutureScenes,
            MonitoringProjector.ScopeIn(
                WhisparrEntityKind.Studio, monitored: true, DateGateSet));
    }

    [Fact]
    public void AHeldStudioCarryingNoDateGateIsMonitoredAtTheWiderScope()
    {
        Assert.Equal(
            MonitorScope.AllScenes,
            MonitoringProjector.ScopeIn(
                WhisparrEntityKind.Studio, monitored: true, DateGateAbsent));
    }

    // No member at all is the same absence as the null the instance answers: its own help text says
    // an empty value is ignored.
    [Fact]
    public void ABodyWithNoDateGateMemberReadsAsTheWiderScope()
    {
        Assert.Equal(
            MonitorScope.AllScenes,
            MonitoringProjector.ScopeIn(
                WhisparrEntityKind.Studio,
                monitored: true,
                """{"id":1,"monitored":true}"""));
    }

    [Fact]
    public void APerformerReportsNoScope()
    {
        Assert.Null(MonitoringProjector.ScopeIn(
            WhisparrEntityKind.Performer, monitored: true, DateGateSet));
        Assert.Null(MonitoringProjector.ScopeIn(
            WhisparrEntityKind.Performer, monitored: true, DateGateAbsent));
    }

    [Fact]
    public void AnUnmonitoredStudioReportsNoScopeWhateverItsBodyCarries()
    {
        Assert.Null(MonitoringProjector.ScopeIn(
            WhisparrEntityKind.Studio, monitored: false, DateGateSet));
        Assert.Null(MonitoringProjector.ScopeIn(
            WhisparrEntityKind.Studio, monitored: false, DateGateAbsent));
    }

    [Theory]
    [MemberData(nameof(BodiesThatReportNothing))]
    public void ABodyThatReportsNothingIsAnsweredWithNoScope(string? body)
    {
        Assert.Null(MonitoringProjector.ScopeIn(
            WhisparrEntityKind.Studio, monitored: true, body));
    }

    // Driven through the mounted route, because every other case here calls the projection. The
    // read-back names a different scope from the request: the host's added studio carries the date
    // gate, and the request asks for none. A view answered from the request would report the scope
    // asked for, so the scope is checked against the read and a disagreement is reported as such.
    [Fact]
    public async Task AnActingRouteReadingBackAnotherScopeReportsThatTheChangeWasNotSeen()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

        var view = await host.MonitorRawAsync(studioId, """{"scope":"allScenes"}""");

        Assert.Equal(MonitorRefusalKind.InstanceDidNotReportTheChange, view.Refusal);
        Assert.Null(view.Scope);
    }

}
