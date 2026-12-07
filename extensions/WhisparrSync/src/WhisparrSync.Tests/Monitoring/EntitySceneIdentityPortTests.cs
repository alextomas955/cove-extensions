using System.Globalization;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// A library reaches millions of files, so a set assembled by loading every row and reducing it in
// memory answers correctly and is unusable. The shape of the read is asserted beside the answer
// for that reason.
public sealed class EntitySceneIdentityPortTests
{
    // The standard spelling of the source the instance identifies against. It differs from the spelling
    // MonitorHost.StoredEndpoint stores, and the host's rule treats the two as one source.
    private const string StandardStashDbAddress = "https://stashdb.org/graphql";

    // A spelling belonging to the other source's namespace.
    private const string OtherNamespaceEndpoint = "theporndb.net/graphql";

    // Larger than a row cap would plausibly be written at.
    private const int SceneCount = 64;

    private const string FirstScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";
    private const string SecondScene = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AStudioAnswersOnlyTheScenesCarryingAnIdentifier()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);
        await host.SeedStudioSceneAsync(studioId, null, null);

        Assert.Equal(
            [FirstScene, SecondScene],
            await IdentitiesOf(host, WhisparrEntityKind.Studio, studioId));
    }

    // The host's same-source rule decides this. Comparing endpoint spellings as strings would
    // answer that an identified video carries no identity, and its scene would be offered to
    // nothing.
    [Fact]
    public async Task ASpellingOfTheSameSourceIsAnsweredRatherThanComparedAsAString()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, StandardStashDbAddress, FirstScene);

        Assert.Equal([FirstScene], await IdentitiesOf(host, WhisparrEntityKind.Studio, studioId));
    }

    // A row in the other source's namespace names nothing an instance reading this one could take.
    [Fact]
    public async Task ARowInTheOtherSourcesNamespaceIsNotAnswered()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, OtherNamespaceEndpoint, FirstScene);

        Assert.Empty(await IdentitiesOf(host, WhisparrEntityKind.Studio, studioId));
    }

    [Fact]
    public async Task ABlankOrWhitespaceIdentifierIsNotAnswered()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, string.Empty);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, "   ");

        Assert.Empty(await IdentitiesOf(host, WhisparrEntityKind.Studio, studioId));
    }

    // A performer's scenes reach it through a join table, not through the column a studio's scenes
    // carry.
    [Fact]
    public async Task APerformersScenesAreAnsweredThroughTheJoinRow()
    {
        await using var host = await MonitorHost.CreateAsync();
        var performerId = await host.SeedPerformerAsync(null, null);
        await host.SeedPerformerSceneAsync(performerId, MonitorHost.StoredEndpoint, FirstScene);

        Assert.Equal(
            [FirstScene], await IdentitiesOf(host, WhisparrEntityKind.Performer, performerId));
    }

    [Fact]
    public async Task NeitherKindAnswersTheOthersScenes()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        var performerId = await host.SeedPerformerAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedPerformerSceneAsync(performerId, MonitorHost.StoredEndpoint, SecondScene);

        Assert.Equal([FirstScene], await IdentitiesOf(host, WhisparrEntityKind.Studio, studioId));
        Assert.Equal(
            [SecondScene], await IdentitiesOf(host, WhisparrEntityKind.Performer, performerId));
    }

    [Fact]
    public async Task AnEntityHoldingNoScenesAnswersNothing()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);

        Assert.Empty(await IdentitiesOf(host, WhisparrEntityKind.Studio, studioId));
    }

    // An id below one answers nothing rather than every scene carrying no entity.
    [Fact]
    public async Task AnIdBelowOneAnswersNothing()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);

        Assert.Empty(await IdentitiesOf(host, WhisparrEntityKind.Studio, 0));
        Assert.Empty(await IdentitiesOf(host, WhisparrEntityKind.Performer, -1));
    }

    [Fact]
    public async Task AKindThisProductDoesNotExpressIsAFaultRatherThanAnEmptyAnswer()
    {
        await using var host = await MonitorHost.CreateAsync();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => IdentitiesOf(host, (WhisparrEntityKind)(-1), 1));
    }

    // A cap on the read would truncate the offer set with no error, so the studio carries more
    // scenes than a cap would plausibly be written at. Each identifier is carried by two scenes, so
    // a read that answered a row rather than an identifier would answer each one twice.
    [Fact]
    public async Task AStudioCarryingManyScenesAnswersEveryIdentifierExactlyOnce()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        var expected = new List<string>();
        for (var scene = 0; scene < SceneCount; scene++)
        {
            var identifier = string.Create(CultureInfo.InvariantCulture, $"scene-{scene:D3}");
            expected.Add(identifier);
            await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, identifier);
            await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, identifier);
        }

        Assert.Equal(expected, await IdentitiesOf(host, WhisparrEntityKind.Studio, studioId));
    }

    private static async Task<List<string>> IdentitiesOf(
        MonitorHost host, WhisparrEntityKind kind, int coveId)
    {
        var identities = new List<string>();
        await foreach (var identity in host.SceneIdentities.SceneIdentitiesFor(
            kind, coveId, MetadataSource.StashDb, TestCt))
        {
            identities.Add(identity);
        }

        return identities;
    }

}
