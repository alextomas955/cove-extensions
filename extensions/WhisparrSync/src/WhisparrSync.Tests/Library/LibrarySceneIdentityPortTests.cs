using System.Collections;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Library;

public sealed class LibrarySceneIdentityPortTests
{
    // A different spelling from the stored one, naming the same source.
    private const string StandardStashDbAddress = "https://stashdb.org/graphql";

    // A spelling belonging to the other source's namespace.
    private const string OtherNamespaceEndpoint = "theporndb.net/graphql";

    private const string FirstScene = "023bacff-8d1d-4f27-bac5-bdaf833f5616";
    private const string SecondScene = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";
    private const string ThirdScene = "7b1e4d90-2c3a-4f81-95d6-0a8b7c6e5f43";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // The root order decides which folders are reached first, so a caller that puts the roots its
    // instance can reach in front reaches something it can act on from the first folder.
    [Fact]
    public async Task FoldersArriveInTheRootOrderTheCallerNamesRatherThanInPathOrder()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedStudioFileAsync(studioId, "/away/videos");
        await host.SeedStudioFileAsync(studioId, "/library/videos");

        // "/away" sorts first by path, so naming it second is what the assertion is about.
        Assert.Equal(
            ["/library/videos", "/away/videos"],
            await FoldersAsync(host, ["/library", "/away"]));

        Assert.Equal(
            ["/away/videos", "/library/videos"],
            await FoldersAsync(host, ["/away", "/library"]));
    }

    // A folder under none of the named roots is still walked, so nothing the library holds is
    // silently left out of the linking half.
    [Fact]
    public async Task AFolderUnderNoneOfTheNamedRootsIsWalkedAfterAllOfThem()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedStudioFileAsync(studioId, "/elsewhere/videos");
        await host.SeedStudioFileAsync(studioId, "/library/videos");

        Assert.Equal(
            ["/library/videos", "/elsewhere/videos"],
            await FoldersAsync(host, ["/library"]));
    }

    // The second order spells the inner root in another case and with a trailing separator.
    [Fact]
    public async Task AFolderUnderNestedRootsIsWalkedOnce()
    {
        await using var host = await MonitorHost.CreateAsync();
        var videoId = await host.SeedStudioSceneAsync(
            await host.SeedStudioAsync(null, null), MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedSceneFileAsync(videoId, "/shared/media/videos");

        Assert.Equal(
            [("/shared/media/videos", FirstScene)],
            await WalkedAsync(host, ["/shared", "/shared/media"]));

        Assert.Equal(
            [("/shared/media/videos", FirstScene)],
            await WalkedAsync(host, ["/Shared/Media/", "/shared"]));
    }

    // The identifiers the folder walk yields are the identity stream's own set, so the run offers
    // the number the count answered however the folders are arranged.
    [Fact]
    public async Task TheFolderWalkYieldsEveryIdentifierTheIdentityStreamDoes()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);
        await host.SeedStudioFileAsync(studioId, "/library/videos");

        var carried = new List<string>();
        await foreach (var row in host.LibraryScenes.SceneIdentitiesByFolder(
            MetadataSource.StashDb, ["/library"], null, TestCt))
        {
            if (row.RemoteId is { } remoteId)
            {
                carried.Add(remoteId);
            }
        }

        Assert.Equal(
            (await IdentitiesAsync(host)).Order(StringComparer.Ordinal),
            carried.Order(StringComparer.Ordinal));
    }

    // The database decides the order both reads arrive in. Under a linguistic collation it is not the
    // ordinal order, so a walk that compared paths itself would pass over the identified folder.
    [Fact]
    public async Task AFolderTheDatabaseSortsAheadOfItsOrdinalPlaceStillCarriesItsIdentifier()
    {
        await using var host = await MonitorHost.CreateAsync();
        await host.SortFolderPathsIgnoringCaseAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioFileAsync(studioId, "/m/blacked");
        var videoId = await host.SeedStudioSceneAsync(
            studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedSceneFileAsync(videoId, "/m/Brazzers");

        var walked = new List<(string? Folder, string? RemoteId)>();
        await foreach (var row in host.LibraryScenes.SceneIdentitiesByFolder(
            MetadataSource.StashDb, ["/m"], null, TestCt))
        {
            walked.Add((row.Folder, row.RemoteId));
        }

        Assert.Equal([("/m/blacked", null), ("/m/Brazzers", FirstScene)], walked);
    }

    // The library can change between the walk's two reads of it. Every scene is still offered, the
    // ones after the renamed folder included.
    [Fact]
    public async Task AFolderRenamedDuringTheWalkHoldsBackNoScene()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        var renamed = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedSceneFileAsync(renamed, "/library/a");
        var after = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);
        await host.SeedSceneFileAsync(after, "/library/b");

        var walked = await WalkedAsync(
            host, new RootsAskedMidWalk(() => host.RenameFolder("/library/a", "/library/z")));

        Assert.Equal(
            [FirstScene, SecondScene],
            walked.Select(row => row.RemoteId).OfType<string>().Order(StringComparer.Ordinal));
    }

    // No root is named, and the first question about them comes between the identifier read and the
    // folder read.
    private sealed class RootsAskedMidWalk(Action onFirstAsked) : IReadOnlyList<string>
    {
        private Action? _onFirstAsked = onFirstAsked;

        public int Count => 0;

        public string this[int index] => throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<string> GetEnumerator()
        {
            Interlocked.Exchange(ref _onFirstAsked, null)?.Invoke();
            return Enumerable.Empty<string>().GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    // One entity's walk reaches its own scenes and folders and nothing of another entity sharing
    // them. A scene with no file is not answered: there is no folder to link it from.
    [Fact]
    public async Task AStudiosWalkHoldsOnlyItsOwnScenesEachAtItsFirstFolder()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        var otherId = await host.SeedStudioAsync(null, null);
        var owned = await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedSceneFileAsync(owned, "/library/b");
        await host.SeedSceneFileAsync(owned, "/library/a");
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, ThirdScene);
        await host.SeedStudioFileAsync(studioId, "/library/c");
        var others = await host.SeedStudioSceneAsync(otherId, MonitorHost.StoredEndpoint, SecondScene);
        await host.SeedSceneFileAsync(others, "/library/a");
        await host.SeedSceneFileAsync(others, "/library/d");

        Assert.Equal(
            [("/library/a", FirstScene), ("/library/b", null), ("/library/c", null)],
            await WalkedAsync(host, [], new MonitoredEntity(WhisparrEntityKind.Studio, studioId)));
    }

    [Fact]
    public async Task APerformersWalkHoldsOnlyTheScenesTheyAppearIn()
    {
        await using var host = await MonitorHost.CreateAsync();
        var performerId = await host.SeedPerformerAsync(null, null);
        var theirs = await host.SeedPerformerSceneAsync(
            performerId, MonitorHost.StoredEndpoint, SecondScene);
        await host.SeedSceneFileAsync(theirs, "/library/a");
        var studios = await host.SeedStudioSceneAsync(
            await host.SeedStudioAsync(null, null), MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedSceneFileAsync(studios, "/library/a");

        Assert.Equal(
            [("/library/a", SecondScene)],
            await WalkedAsync(host, [], new MonitoredEntity(WhisparrEntityKind.Performer, performerId)));
    }

    private static async Task<List<(string? Folder, string? RemoteId)>> WalkedAsync(
        MonitorHost host, IReadOnlyList<string> rootOrder, MonitoredEntity? within = null)
    {
        var walked = new List<(string? Folder, string? RemoteId)>();
        await foreach (var row in host.LibraryScenes.SceneIdentitiesByFolder(
            MetadataSource.StashDb, rootOrder, within, TestCt))
        {
            walked.Add((row.Folder, row.RemoteId));
        }

        return walked;
    }

    private static async Task<IReadOnlyList<string>> FoldersAsync(
        MonitorHost host, IReadOnlyList<string> rootOrder)
    {
        var folders = new List<string>();
        await foreach (var row in host.LibraryScenes.SceneIdentitiesByFolder(
            MetadataSource.StashDb, rootOrder, null, TestCt))
        {
            if (row.Folder is { } folder && !folders.Contains(folder, StringComparer.Ordinal))
            {
                folders.Add(folder);
            }
        }

        return folders;
    }

    [Fact]
    public async Task EveryIdentifiedSceneInTheLibraryIsAnsweredWhicheverEntityItSitsUnder()
    {
        await using var host = await MonitorHost.CreateAsync();
        await host.SeedStudioSceneAsync(
            await host.SeedStudioAsync(null, null), MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedPerformerSceneAsync(
            await host.SeedPerformerAsync(null, null), MonitorHost.StoredEndpoint, SecondScene);

        Assert.Equal([FirstScene, SecondScene], await IdentitiesAsync(host));
    }

    [Fact]
    public async Task ASpellingOfTheSameSourceIsAnsweredRatherThanComparedAsAString()
    {
        await using var host = await MonitorHost.CreateAsync();
        await host.SeedStudioSceneAsync(
            await host.SeedStudioAsync(null, null), StandardStashDbAddress, FirstScene);

        Assert.Equal([FirstScene], await IdentitiesAsync(host));
    }

    [Fact]
    public async Task ASceneIdentifiedOnlyInTheOtherNamespaceIsNotAnswered()
    {
        await using var host = await MonitorHost.CreateAsync();
        await host.SeedStudioSceneAsync(
            await host.SeedStudioAsync(null, null), OtherNamespaceEndpoint, FirstScene);

        Assert.Empty(await IdentitiesAsync(host));
    }

    [Fact]
    public async Task ASceneCarryingNoRowIsCountedAsUnidentified()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedStudioSceneAsync(studioId, null, null);

        Assert.Equal(1, await UnidentifiedAsync(host));
    }

    // The identifier it carries is not one the connected instance names entries by, so it is as
    // unregistrable as a scene carrying none.
    [Fact]
    public async Task ASceneIdentifiedOnlyInTheOtherNamespaceIsCountedAsUnidentified()
    {
        await using var host = await MonitorHost.CreateAsync();
        await host.SeedStudioSceneAsync(
            await host.SeedStudioAsync(null, null), OtherNamespaceEndpoint, FirstScene);

        Assert.Equal(1, await UnidentifiedAsync(host));
    }

    // The pair is two rows in the database and one identified scene under the host's own rule. A
    // count that read the rows would report fewer unidentified scenes than there are.
    [Fact]
    public async Task ASceneCarryingTwoSpellingsOfOneSourceIsCountedIdentifiedOnce()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        var videoId = await host.SeedStudioSceneAsync(
            studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.AddSceneIdentityAsync(videoId, StandardStashDbAddress, FirstScene);
        await host.SeedStudioSceneAsync(studioId, null, null);

        Assert.Equal(1, await UnidentifiedAsync(host));
    }

    // The count and the stream are separate members and a reader adds their answers together, so
    // both are checked on the same library.
    [Fact]
    public async Task ALibraryWithNothingIdentifiedAnswersNoIdentifierAndCountsEveryScene()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, null, null);
        await host.SeedStudioSceneAsync(studioId, null, null);

        Assert.Empty(await IdentitiesAsync(host));
        Assert.Equal(2, await UnidentifiedAsync(host));
    }

    [Fact]
    public async Task SeveralIdentifiedScenesUnderOneEntityAreAllAnswered()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(null, null);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, FirstScene);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, SecondScene);
        await host.SeedStudioSceneAsync(studioId, MonitorHost.StoredEndpoint, ThirdScene);

        Assert.Equal([FirstScene, SecondScene, ThirdScene], await IdentitiesAsync(host));
    }

    private static async Task<List<string>> IdentitiesAsync(MonitorHost host)
    {
        var answered = new List<string>();
        await foreach (var identity in host.LibraryScenes
            .SceneIdentities(MetadataSource.StashDb, TestCt)
            .WithCancellation(TestCt))
        {
            answered.Add(identity);
        }

        answered.Sort(StringComparer.Ordinal);
        return answered;
    }

    private static Task<int> UnidentifiedAsync(MonitorHost host)
        => host.LibraryScenes.CountUnidentifiedAsync(MetadataSource.StashDb, TestCt);
}
