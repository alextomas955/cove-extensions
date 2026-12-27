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

        Assert.Equal(RefusalKind.NotConfigured, view.Refusal);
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

        Assert.Equal(RefusalKind.NoIdentityInThisNamespace, said.Refusal.Kind);
        Assert.DoesNotContain(
            host.Whisparr.Requests,
            sent => sent.Route.StartsWith("movie", StringComparison.Ordinal)
                || sent.Route.StartsWith("exclusions", StringComparison.Ordinal));
    }

    // Two rows that name one scene are one link. A row of another source takes no part.
    [Theory]
    [InlineData("https://stashdb.org/graphql", ExampleLibrary.OtherScene, RefusalKind.SeveralIdentitiesInThisNamespace)]
    [InlineData("https://stashdb.org/graphql", ExampleLibrary.OwnedScene, RefusalKind.WhisparrHasNoEntryForScene)]
    [InlineData("theporndb.net/graphql", ExampleLibrary.OtherScene, RefusalKind.WhisparrHasNoEntryForScene)]
    public async Task ASecondLinkIsAConflictOnlyWhereItNamesAnotherSceneInTheSameSource(
        string endpoint, string linked, RefusalKind refusal)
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
            refusal is RefusalKind.WhisparrHasNoEntryForScene,
            host.Whisparr.Requests.Any(sent => sent.Is(HttpMethod.Get, "movie")));
    }
}
