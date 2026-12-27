using System.Text.Json;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Options;

namespace WhisparrSync.Tests.Import;

public sealed class ImportRefusalProjectorTests
{
    private const string Root = "/whisparr-media";
    private const string Other = "/whisparr-other";

    // The entry's size is what the aggregate promises: whatever a library throws at it, one root's line
    // is a count and three paths. Four is the boundary at which the first path is dropped.
    [Theory]
    [InlineData(4, new[] { "/whisparr-media/4.mp4", "/whisparr-media/3.mp4", "/whisparr-media/2.mp4" })]
    [InlineData(100, new[] { "/whisparr-media/100.mp4", "/whisparr-media/99.mp4", "/whisparr-media/98.mp4" })]
    public void ARefusalBeyondTheThirdDropsTheOldestAndLeadsWithTheNewest(int refusals, string[] newest)
    {
        var entry = Assert.Single(Refusals(refusals));

        Assert.Equal(refusals, entry.CountSinceLastSuccess);
        Assert.Equal(ImportRootRefusals.NewestPathsKept, entry.NewestPaths.Count);
        Assert.Equal(newest, entry.NewestPaths.Select(path => path.Path));
    }

    // An over-long path is stored shortened, so a fold comparing the reported path against the stored
    // one never matches it against itself: one root reporting one path twice would take two of the
    // three slots its line keeps.
    [Fact]
    public void ARepeatedOverLongPathNeitherLengthensTheListNorCountsTwice()
    {
        var path = Root + "/" + new string('a', ImportRefusalEntry.PathMaxLength);

        var once = Refuse(
            [], Root, path, ImportRefusalCause.NotFoundUnderAnyRoot);
        var twice = Refuse(
            once, Root, path, ImportRefusalCause.NotFoundUnderAnyRoot);

        var entry = Assert.Single(twice);
        Assert.Equal(1, entry.CountSinceLastSuccess);
        Assert.Single(entry.NewestPaths);

        // The whole aggregate is unchanged, which is the reading the caller skips a write on.
        Assert.Equal(once, twice);
    }

    // Still one entry and still one count: the delivery said something new about a path the root
    // already lists, not that the root failed again.
    [Fact]
    public void ARepeatedPathWithANewCauseCarriesTheNewCause()
    {
        var once = Refuse(
            [], Root, "/whisparr-media/one.mp4", ImportRefusalCause.NotFoundUnderAnyRoot);
        var again = Refuse(
            once, Root, "/whisparr-media/one.mp4", ImportRefusalCause.AmbiguousCandidates);

        var entry = Assert.Single(again);
        Assert.Equal(1, entry.CountSinceLastSuccess);
        Assert.Equal(
            ImportRefusalCause.AmbiguousCandidates,
            Assert.Single(entry.NewestPaths).Cause);
    }

    // A redelivery may name the scene where the first delivery named none, and Try again has to run
    // the newer one.
    [Fact]
    public void ARepeatedPathWithTheSameCauseCarriesTheNewerDelivery()
    {
        var once = Refuse(
            [],
            Root,
            "/whisparr-media/one.mp4",
            ImportRefusalCause.NotFoundUnderAnyRoot,
            new ImportRefusalDelivery { ReportedSize = 10 });
        var again = Refuse(
            once,
            Root,
            "/whisparr-media/one.mp4",
            ImportRefusalCause.NotFoundUnderAnyRoot,
            new ImportRefusalDelivery { RemoteId = "scene-1", ReportedSize = 10 });

        var entry = Assert.Single(again);
        Assert.Equal(1, entry.CountSinceLastSuccess);
        Assert.Equal("scene-1", Assert.Single(entry.NewestPaths).Delivery?.RemoteId);
    }

    [Fact]
    public void EachListedPathKeepsItsOwnCause()
    {
        var folded = Refuse(
            Refuse(
                [], Root, "/whisparr-media/missing.mp4", ImportRefusalCause.NotFoundUnderAnyRoot),
            Root,
            "/whisparr-media/twice.mp4",
            ImportRefusalCause.AmbiguousCandidates);

        Assert.Equal(
            [ImportRefusalCause.AmbiguousCandidates, ImportRefusalCause.NotFoundUnderAnyRoot],
            Assert.Single(folded).NewestPaths.Select(path => path.Cause));
    }

    [Theory]
    [InlineData("/whisparr-media/")]
    [InlineData("/whisparr-media\\")]
    public void TwoSpellingsOfOneRootFoldIntoOneEntry(string trailing)
    {
        var folded = Refuse(
            Refuse(
                [], Root, "/whisparr-media/one.mp4", ImportRefusalCause.NotFoundUnderAnyRoot),
            trailing,
            "/whisparr-media/two.mp4",
            ImportRefusalCause.NotFoundUnderAnyRoot);

        var entry = Assert.Single(folded);
        Assert.Equal(Root, entry.Root);
        Assert.Equal(2, entry.CountSinceLastSuccess);
    }

    [Theory]
    [InlineData(1, new int[0])]
    [InlineData(3, new[] { 2 })]
    public void ALineWhoseLastListedFileClearsKeepsOnlyItsUnlistedCount(
        int countBefore, int[] countsAfter)
    {
        ImportRootRefusals[] before =
        [
            new()
            {
                Root = "",
                CountSinceLastSuccess = countBefore,
                NewestPaths =
                [
                    new() { Path = "/whisparr-other/a.mp4", Cause = ImportRefusalCause.AmbiguousIdentity },
                ],
            },
        ];

        var after = Succeed(before, Other, "/whisparr-other/a.mp4");

        Assert.Equal(countsAfter, after.Select(line => line.CountSinceLastSuccess));
        Assert.All(after, line => Assert.Empty(line.NewestPaths));
    }

    // Its control is a count one below the bound, which does move: without it a fold that never counted
    // at all would satisfy the assertion.
    [Fact]
    public void TheCountAtItsBoundDoesNotBecomeNegative()
    {
        var atBound = Refuse(
            [new ImportRootRefusals { Root = Root, CountSinceLastSuccess = int.MaxValue }],
            Root,
            "/whisparr-media/one.mp4",
            ImportRefusalCause.NotFoundUnderAnyRoot);
        Assert.Equal(int.MaxValue, Assert.Single(atBound).CountSinceLastSuccess);

        var belowBound = Refuse(
            [new ImportRootRefusals { Root = Root, CountSinceLastSuccess = int.MaxValue - 1 }],
            Root,
            "/whisparr-media/one.mp4",
            ImportRefusalCause.NotFoundUnderAnyRoot);
        Assert.Equal(int.MaxValue, Assert.Single(belowBound).CountSinceLastSuccess);
    }

    // The spelling the stored blob carries, transcribed rather than computed from the model so that it
    // can disagree with it. A spec that reads the blob out of Cove's own bulk data route has nothing
    // else to check its field names and its enum spelling against.
    [Fact]
    public void TheStoredAggregateCarriesTheSpellingTheBannerIsReadBy()
    {
        var stored = JsonSerializer.Serialize(
            new WhisparrSyncOptions
            {
                InstanceSettings = new()
                {
                    ImportRefusals = Refuse(
                        [],
                        Root,
                        "/whisparr-media/one.mp4",
                        ImportRefusalCause.NotFoundUnderAnyRoot,
                        new ImportRefusalDelivery
                        {
                            Source = MetadataSource.StashDb,
                            RemoteId = "scene-1",
                            ReportedSize = 10,
                        }),
                },
            },
            WhisparrSyncOptions.JsonOptions);

        Assert.Contains(
            """
            "ImportRefusals":[{"Root":"/whisparr-media","CountSinceLastSuccess":1,"NewestPaths":[{"Path":"/whisparr-media/one.mp4","Cause":"notFoundUnderAnyRoot","Delivery":{"Source":"stashDb","RemoteId":"scene-1","ReportedSize":10}}]}]
            """,
            stored,
            StringComparison.Ordinal);
    }

    private static List<ImportRootRefusals> Refusals(int count)
    {
        List<ImportRootRefusals> folded = [];
        for (var refusal = 1; refusal <= count; refusal++)
        {
            folded = Refuse(
                folded,
                Root,
                $"/whisparr-media/{refusal}.mp4",
                ImportRefusalCause.NotFoundUnderAnyRoot);
        }

        return folded;
    }

    // A new file that no earlier pass has read, as Whisparr delivers it.
    private static List<ImportRootRefusals> Refuse(
        IReadOnlyList<ImportRootRefusals> current,
        string root,
        string path,
        ImportRefusalCause cause,
        ImportRefusalDelivery? delivery = null)
        => ImportRefusalProjector.Refuse(current, root, path, cause, delivery, onlyIfListed: false);

    private static List<ImportRootRefusals> Succeed(
        IReadOnlyList<ImportRootRefusals> current, string root, string path)
        => ImportRefusalProjector.Succeed(current, root, path, clearsItsRoot: true);
}
