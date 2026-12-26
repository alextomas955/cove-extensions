using System.Text.Json;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Options;

namespace WhisparrSync.Tests.Import;

public sealed class ImportRefusalProjectorTests
{
    private const string Root = "/whisparr-media";
    private const string Other = "/whisparr-other";

    [Fact]
    public void TheFirstRefusalForARootOpensThatRootsLine()
    {
        var folded = ImportRefusalProjector.Refuse(
            [], Root, "/whisparr-media/one.mp4", ImportRefusalCause.NotFoundUnderAnyRoot);

        var entry = Assert.Single(folded);
        Assert.Equal(Root, entry.Root);
        Assert.Equal(1, entry.CountSinceLastSuccess);
        Assert.Equal(
            [new ImportRefusalEntry
            {
                Path = "/whisparr-media/one.mp4",
                Cause = ImportRefusalCause.NotFoundUnderAnyRoot,
            }],
            entry.NewestPaths);
    }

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
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARepeatedPathNeitherLengthensTheListNorCountsTwice(bool overLong)
    {
        var path = overLong
            ? Root + "/" + new string('a', ImportRefusalEntry.PathMaxLength)
            : "/whisparr-media/one.mp4";

        var once = ImportRefusalProjector.Refuse(
            [], Root, path, ImportRefusalCause.NotFoundUnderAnyRoot);
        var twice = ImportRefusalProjector.Refuse(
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
        var once = ImportRefusalProjector.Refuse(
            [], Root, "/whisparr-media/one.mp4", ImportRefusalCause.NotFoundUnderAnyRoot);
        var again = ImportRefusalProjector.Refuse(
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
        var once = ImportRefusalProjector.Refuse(
            [],
            Root,
            "/whisparr-media/one.mp4",
            ImportRefusalCause.NotFoundUnderAnyRoot,
            new ImportRefusalDelivery { ReportedSize = 10 });
        var again = ImportRefusalProjector.Refuse(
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
        var folded = ImportRefusalProjector.Refuse(
            ImportRefusalProjector.Refuse(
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
        var folded = ImportRefusalProjector.Refuse(
            ImportRefusalProjector.Refuse(
                [], Root, "/whisparr-media/one.mp4", ImportRefusalCause.NotFoundUnderAnyRoot),
            trailing,
            "/whisparr-media/two.mp4",
            ImportRefusalCause.NotFoundUnderAnyRoot);

        var entry = Assert.Single(folded);
        Assert.Equal(Root, entry.Root);
        Assert.Equal(2, entry.CountSinceLastSuccess);
    }

    [Fact]
    public void ADeliveryUnderNoRootLandsUnderTheStatedPlaceholder()
    {
        var folded = ImportRefusalProjector.Refuse(
            [],
            ImportRefusalProjector.NoReportedRoot,
            "/elsewhere/one.mp4",
            ImportRefusalCause.NotFoundUnderAnyRoot);

        var entry = Assert.Single(folded);
        Assert.Equal(ImportRefusalProjector.NoReportedRoot, entry.Root);
        Assert.Equal(1, entry.CountSinceLastSuccess);
    }

    [Theory]
    [InlineData(ImportRefusalCause.NotFoundUnderAnyRoot, Root)]
    [InlineData(ImportRefusalCause.AmbiguousCandidates, Root)]
    [InlineData(ImportRefusalCause.Unreadable, Root)]
    [InlineData(ImportRefusalCause.NotPlacedInLibrary, Root)]
    [InlineData(ImportRefusalCause.OutsideWhisparrRootFolders, "")]
    [InlineData(ImportRefusalCause.NoWhisparrRootFolders, "")]
    [InlineData(ImportRefusalCause.WhisparrRootFoldersNotRead, "")]
    [InlineData(ImportRefusalCause.NoLibraryFolders, "")]
    [InlineData(ImportRefusalCause.AmbiguousIdentity, "")]
    [InlineData(ImportRefusalCause.HeldWithoutScene, "")]
    [InlineData(ImportRefusalCause.HeldByAnotherVideo, "")]
    public void ARefusalIsCountedUnderItsRootOnlyWhenTheRootIsAtFault(
        ImportRefusalCause cause, string line)
    {
        var folded = ImportRefusalProjector.Refuse([], Root, "/whisparr-media/one.mp4", cause);

        Assert.Equal(line, Assert.Single(folded).Root);
    }

    [Fact]
    public void ASuccessTakesThatFileOffEveryOtherLine()
    {
        var before = ImportRefusalProjector.Refuse(
            ImportRefusalProjector.Refuse(
                [], Other, "/whisparr-other/a.mp4", ImportRefusalCause.AmbiguousIdentity),
            Other,
            "/whisparr-other/b.mp4",
            ImportRefusalCause.HeldWithoutScene);

        var after = ImportRefusalProjector.Succeed(before, Other, "/whisparr-other/a.mp4");

        var line = Assert.Single(after);
        Assert.Equal("", line.Root);
        Assert.Equal(1, line.CountSinceLastSuccess);
        Assert.Equal(["/whisparr-other/b.mp4"], line.NewestPaths.Select(path => path.Path));
    }

    [Fact]
    public void ASuccessForAnotherFileLeavesSetupRefusalsListed()
    {
        var before = ImportRefusalProjector.Refuse(
            ImportRefusalProjector.Refuse(
                ImportRefusalProjector.Refuse(
                    [], Other, "/whisparr-other/a.mp4", ImportRefusalCause.NoWhisparrRootFolders),
                Other,
                "/whisparr-other/b.mp4",
                ImportRefusalCause.NoLibraryFolders),
            Other,
            "/whisparr-other/c.mp4",
            ImportRefusalCause.OutsideWhisparrRootFolders);

        Assert.Equal(before, ImportRefusalProjector.Succeed(before, Root, "/whisparr-media/new.mp4"));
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

        var after = ImportRefusalProjector.Succeed(before, Other, "/whisparr-other/a.mp4");

        Assert.Equal(countsAfter, after.Select(line => line.CountSinceLastSuccess));
        Assert.All(after, line => Assert.Empty(line.NewestPaths));
    }

    [Fact]
    public void ASuccessOnOneOfThreeRootsLeavesTheOtherTwoAsTheyWere()
    {
        var before = ImportRefusalProjector.Refuse(
            ImportRefusalProjector.Refuse(
                Refusals(2), Other, "/whisparr-other/one.mp4", ImportRefusalCause.AmbiguousCandidates),
            "/whisparr-third",
            "/whisparr-third/one.mp4",
            ImportRefusalCause.Unreadable);

        var after = ImportRefusalProjector.Succeed(before, Root, "/whisparr-media/1.mp4");

        Assert.Equal(
            before.Where(entry => entry.Root != Root),
            after);
    }

    [Fact]
    public void ASuccessForARootWithNoLineChangesNothing()
    {
        var before = Refusals(2);

        Assert.Equal(before, ImportRefusalProjector.Succeed(before, Other, "/whisparr-other/new.mp4"));
    }

    // Its control is a count one below the bound, which does move: without it a fold that never counted
    // at all would satisfy the assertion.
    [Fact]
    public void TheCountAtItsBoundDoesNotBecomeNegative()
    {
        var atBound = ImportRefusalProjector.Refuse(
            [new ImportRootRefusals { Root = Root, CountSinceLastSuccess = int.MaxValue }],
            Root,
            "/whisparr-media/one.mp4",
            ImportRefusalCause.NotFoundUnderAnyRoot);
        Assert.Equal(int.MaxValue, Assert.Single(atBound).CountSinceLastSuccess);

        var belowBound = ImportRefusalProjector.Refuse(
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
                    ImportRefusals = ImportRefusalProjector.Refuse(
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
            folded = ImportRefusalProjector.Refuse(
                folded,
                Root,
                $"/whisparr-media/{refusal}.mp4",
                ImportRefusalCause.NotFoundUnderAnyRoot);
        }

        return folded;
    }
}
