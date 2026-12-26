using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// Which studio or performer of Whisparr a press means. Only the links stored with it in Cove say so.
public sealed class EntityIdentityTests
{
    private const string AnotherSpelling = "https://www.stashdb.org/graphql";

    // The studio carries an id Whisparr knows, stored as an id of the other source. An answer about
    // the state of the studio names the source that has no link.
    [Theory]
    [InlineData("monitor", "stashDb")]
    [InlineData("unmonitor", "stashDb")]
    [InlineData("scope", "stashDb")]
    [InlineData("search-all-monitored", "stashDb")]
    [InlineData("add-all-missing", null)]
    [InlineData("reflect-owned", null)]
    public async Task APressOnAStudioWithNoLinkToTheSourceOfWhisparrSendsNothing(string verb, string? source)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var studio = await host.Library.StudioAsync(ExampleLibrary.Studio, IdentityEndpoint.ThePornDb);

        var answered = await host.PostAsync<JsonObject>(
            $"entity/studio/{studio}/{verb}", new { scope = "futureScenes" });

        Assert.Equal("noIdentityInThisNamespace", answered["refusal"]!.GetValue<string>());
        Assert.Equal(source, answered["source"]?.GetValue<string>());
        Assert.Empty(host.Whisparr.Requests);
        Assert.Empty(host.Jobs.Enqueued);
    }

    // The library stores one source in several spellings.
    [Theory]
    [InlineData(AnotherSpelling, ExampleLibrary.OtherScene, MonitorRefusalKind.SeveralIdentitiesInThisNamespace)]
    [InlineData(AnotherSpelling, ExampleLibrary.Studio, MonitorRefusalKind.None)]
    [InlineData(IdentityEndpoint.ThePornDb, ExampleLibrary.OtherScene, MonitorRefusalKind.None)]
    public async Task OnlyTwoIdsOfTheSourceOfWhisparrLeaveTheStudioUnnamed(
        string endpoint, string secondId, MonitorRefusalKind refusal)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: false);
        await host.LinkStudioAsync(1, secondId, endpoint);

        var view = await host.PressEntityAsync("monitor");

        Assert.Equal(refusal, view.Refusal);
        Assert.Equal(
            refusal == MonitorRefusalKind.None ? [ExampleLibrary.Studio] : [],
            host.Whisparr.Studios.Select(studio => studio["foreignId"]!.GetValue<string>()));
        Assert.Equal(refusal == MonitorRefusalKind.None, host.Whisparr.Requests.Count > 0);
    }

    [Fact]
    public async Task WhereWhisparrTakesItsScenesFromThePornDbTheLinkToThatSourceNamesTheStudio()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.TakeScenesFromThePornDb();
        var both = await host.Library.StudioAsync(ExampleLibrary.OtherScene);
        await host.LinkStudioAsync(both, ExampleLibrary.Studio, IdentityEndpoint.ThePornDb);
        var stashDbOnly = await host.Library.StudioAsync(ExampleLibrary.Studio);
        host.Whisparr.HoldsStudio(ExampleLibrary.Studio);

        Assert.True((await host.ReadEntityAsync(coveId: both)).Monitored);
        var unnamed = await host.ReadEntityAsync(coveId: stashDbOnly);

        Assert.Equal(
            (MonitorRefusalKind.NoIdentityInThisNamespace, MetadataSource.ThePornDb), (unnamed.Refusal, unnamed.Source));
    }
}
