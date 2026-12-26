using Cove.Core.Entities;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Scene;

// A reader is told the first thing that stops the action: no connection, then the scene's links in
// Cove, then the scene not being in Whisparr.
public sealed class SceneRefusalPrecedenceTests
{
    [Fact]
    public async Task ASceneWithNoLinkIsNotLookedAtWhereWhisparrIsNotConnected()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);
        var scene = await host.Library.SceneAsync();

        var view = await host.GetAsync<SceneDetailView>($"scene/{scene}");

        Assert.Equal(SceneRefusalKind.NoInstanceConnected, view.Refusal);
        Assert.Empty(host.Whisparr.Requests);
    }

    [Theory]
    [InlineData("add")]
    [InlineData("monitor")]
    [InlineData("unmonitor")]
    [InlineData("search")]
    [InlineData("exclude")]
    [InlineData("remove-exclusion")]
    public async Task ASceneWithNoLinkIsRefusedForThatAndNeverLookedFor(string pressed)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var scene = await host.Library.SceneAsync();
        await host.HoldSetupAsync();

        var said = await host.PostAsync<SceneActionResult>($"scene/{scene}/{pressed}");

        Assert.Equal(SceneRefusalKind.NoIdentityInThisNamespace, said.Refusal);
        Assert.DoesNotContain(
            host.Whisparr.Requests,
            sent => sent.Route.StartsWith("movie", StringComparison.Ordinal)
                || sent.Route.StartsWith("exclusions", StringComparison.Ordinal));
    }

    // Two rows that name one scene are one link. A row of another source takes no part.
    [Theory]
    [InlineData("https://stashdb.org/graphql", ExampleLibrary.OtherScene, SceneRefusalKind.SeveralIdentitiesInThisNamespace)]
    [InlineData("https://stashdb.org/graphql", ExampleLibrary.OwnedScene, SceneRefusalKind.WhisparrHasNoEntryForScene)]
    [InlineData("theporndb.net/graphql", ExampleLibrary.OtherScene, SceneRefusalKind.WhisparrHasNoEntryForScene)]
    public async Task ASecondLinkIsAConflictOnlyWhereItNamesAnotherSceneInTheSameSource(
        string endpoint, string linked, SceneRefusalKind refusal)
    {
        await using var host = await ExampleLibrary.StartAsync(held: false);
        await using (var db = host.NewContext())
        {
            db.Add(new VideoRemoteId { VideoId = 1, Endpoint = endpoint, RemoteId = linked });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        host.Whisparr.Forget();
        var said = await host.PostAsync<SceneActionResult>("scene/1/search");

        Assert.Equal(new SceneActionResult(refusal, SearchIsWithWhisparr: false), said);
        Assert.Empty(host.Whisparr.Writes);
        Assert.Equal(
            refusal is SceneRefusalKind.WhisparrHasNoEntryForScene,
            host.Whisparr.Requests.Any(sent => sent.Is(HttpMethod.Get, "movie")));
    }
}
