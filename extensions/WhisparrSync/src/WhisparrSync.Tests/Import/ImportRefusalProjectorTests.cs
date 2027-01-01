using System.Text.Json;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Options;

namespace WhisparrSync.Tests.Import;

public sealed class ImportRefusalProjectorTests
{
    private const string Root = "/whisparr-media";

    // Three paths are kept, so four refusals are where the first path is dropped.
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

    // An entry whose path is too long to run again has no time.
    [Fact]
    public void ANewFileIsListedBeforeEntriesThatHaveNoTime()
    {
        var after = Refuse(
            Refusals(3),
            Root,
            "/whisparr-media/new.mp4",
            ImportRefusalCause.NotFoundUnderAnyRoot,
            new ImportRefusalDelivery { RecordedAt = DateTimeOffset.UnixEpoch });

        Assert.Equal(
            ["/whisparr-media/new.mp4", "/whisparr-media/3.mp4", "/whisparr-media/2.mp4"],
            Assert.Single(after).NewestPaths.Select(path => path.Path));
    }

    // An over-long path is stored shortened, so the reported path has to be shortened before it is
    // compared.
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

        // The caller skips a write where the whole aggregate is unchanged.
        Assert.Equal(once, twice);
    }

    // The delivery said something new about a path the root already lists, not that the root failed
    // again.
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

        var after = ImportRefusalProjector.Succeed(before, "/whisparr-other/a.mp4");

        Assert.Equal(countsAfter, after.Select(line => line.CountSinceLastSuccess));
        Assert.All(after, line => Assert.Empty(line.NewestPaths));
    }

    // Whisparr can have got another file at the same path since it was asked, and that one can still arrive.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFileThatCanNeverArriveLeavesTheListUnlessItsEntryChanged(bool changed)
    {
        const string path = "/whisparr-media/a.mp4";
        var before = ListedAt(
            Refuse([], Root, "/whisparr-media/other.mp4", ImportRefusalCause.NotFoundUnderAnyRoot), path, 0);
        var asked = before[0].NewestPaths[0];
        if (changed)
        {
            before = ListedAt(before, path, 1);
        }

        var after = ImportRefusalProjector.Forget(before, [asked]);

        string[] expected = changed ? [path, "/whisparr-media/other.mp4"] : ["/whisparr-media/other.mp4"];
        Assert.Equal(expected, Assert.Single(after).NewestPaths.Select(listed => listed.Path));
    }

    [Fact]
    public void AListedPathThatGetsANewerFileIsListedFirst()
    {
        List<ImportRootRefusals> folded = [];
        foreach (var n in new[] { 1, 2, 3 })
        {
            folded = ListedAt(folded, $"/whisparr-media/{n}.mp4", n);
        }

        var after = ListedAt(folded, "/whisparr-media/1.mp4", 4);

        Assert.Equal(
            ["/whisparr-media/1.mp4", "/whisparr-media/3.mp4", "/whisparr-media/2.mp4"],
            Assert.Single(after).NewestPaths.Select(listed => listed.Path));
    }

    // The case one below the bound does move, so a fold that never counted would show.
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

    // The spelling is written out, so that it can disagree with the model. Nothing else checks the
    // names that the stored blob carries.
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
            "ImportRefusals":[{"Root":"/whisparr-media","CountSinceLastSuccess":1,"NewestPaths":[{"Path":"/whisparr-media/one.mp4","Cause":"notFoundUnderAnyRoot","HeldId":null,"Delivery":{"Source":"stashDb","RemoteId":"scene-1","MovieId":null,"ReportedSize":10,"RecordedAt":null,"IsInPlace":false}}]}]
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
        => ImportRefusalProjector.Refuse(
            current,
            root,
            new ImportRefusalEntry { Path = path, Cause = cause, Delivery = delivery },
            onlyIfListed: false);

    private static List<ImportRootRefusals> ListedAt(
        IReadOnlyList<ImportRootRefusals> current, string path, int second)
        => Refuse(
            current,
            Root,
            path,
            ImportRefusalCause.NotFoundUnderAnyRoot,
            new ImportRefusalDelivery { RecordedAt = DateTimeOffset.UnixEpoch.AddSeconds(second) });
}
