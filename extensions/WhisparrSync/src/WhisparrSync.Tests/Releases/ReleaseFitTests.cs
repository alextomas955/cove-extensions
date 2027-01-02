using WhisparrSync.Contracts;
using WhisparrSync.Releases;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Releases;

// A wrong likely match has the user download the wrong scene, and a missed one has them think that there
// is nothing to find.
public sealed class ReleaseFitTests
{
    private const int SceneId = 41;

    private static readonly SceneToFind Boats = new(
        SceneId, "Paper Boats in the Rain", new DateOnly(2024, 3, 12), "Northern Films", ["Ada Byron", "Mary Shelley"], false);

    private static readonly SceneToFind Numbered = new(
        SceneId, "New Girl Tries Kayaking Scene #18-33", new DateOnly(2018, 8, 2), "Harbor Auditions", ["Ada Byron"], false);

    [Theory]
    [InlineData("Northern.Films.Paper.Boats.In.The.Rain.1080p", "Title,Studio")]
    [InlineData("[NorthernFilms.com] PAPER BOATS in the rain", "Title,Studio")]
    [InlineData("Бумажные лодки / Paper Boats in the Rain (Ada Byron) [2024]", "Title,Performer")]
    [InlineData("NorthernFilms 24 03 12 Ada Byron Paper Boats In The Rain XXX", "Title,Studio,Performer,Date")]
    [InlineData("northernfilms.24.03.11.ada.byron.xxx.1080p", "Studio,Performer,Date")]
    [InlineData("Ada Byron, Mary Shelley - rainy day [12.03.2024, 1080p]", "Performer,Date")]
    public void AReleaseThatNamesTheSceneIsLikely(string title, string facts)
        => Assert.Equal((ReleaseMatch.Likely, facts, null), Judged(Boats, title));

    // Each holds one thing of the scene, which many other scenes have too.
    [Theory]
    [InlineData("Paper Boats in the Rain 1080p")]
    [InlineData("Northern Films - Glass Kites 1080p")]
    [InlineData("Ada Byron - Glass Kites 1080p")]
    [InlineData("Glass Kites [12.03.2024]")]
    [InlineData("Northern Films - Glass Kites [12.03.2024]")]
    [InlineData("Ada Byron - Glass Kites [12.03.2024]")]
    [InlineData("Northern Films - Boats in the Harbor 1080p")]
    [InlineData("Adam Byronson - Paper Boats in the Rain")]
    public void AReleaseThatSharesOneThingWithTheSceneIsNotLikely(string title)
        => Assert.Equal((ReleaseMatch.Other, "", null), Judged(Boats, title));

    [Theory]
    [InlineData("Northern Films - Paper Boats in the Rain [02.08.2018, 1080p]", "02.08.2018")]
    [InlineData("NorthernFilms 18 08 02 Paper Boats In The Rain", "18 08 02")]
    [InlineData("Northern Films - Paper Boats in the Rain (2018-08-02)", "2018-08-02")]
    public void AnotherDateMakesALikelyMatchAPossibleOne(string title, string asWritten)
        => Assert.Equal((ReleaseMatch.Possible, "Title,Studio", asWritten), Judged(Boats, title));

    [Theory]
    [InlineData("24.03.12")]
    [InlineData("12.03.24")]
    [InlineData("03.12.24")]
    [InlineData("03-12-2024")]
    public void TheDateOfTheSceneIsReadInEachOrder(string asWritten)
        => Assert.Equal(
            (ReleaseMatch.Likely, "Title,Studio,Date", null),
            Judged(Boats, $"Northern Films - Paper Boats in the Rain [{asWritten}]"));

    // A name can hold the date of the upload too.
    [Fact]
    public void ADateOfTheSceneBesideAnotherDateIsTheDateOfTheScene()
        => Assert.Equal(
            (ReleaseMatch.Likely, "Title,Studio,Date", null),
            Judged(Boats, "Northern Films - Paper Boats in the Rain [2024-03-12] upload 01.01.2025"));

    [Fact]
    public void AListOfTagsDoesNotHoldTheTitle()
    {
        var scene = Boats with { Title = "Rainy Boat Outdoor" };

        Assert.Equal(ReleaseMatch.Likely, Judged(scene, "Northern Films - Rainy outdoor boat").Match);
        Assert.Equal(
            ReleaseMatch.Other, Judged(scene, "Northern Films - Glass Kites [Rainy, Boat, Outdoor, 1080p]").Match);
    }

    // The studio gives many scenes nearly the same title.
    [Theory]
    [InlineData("HarborAuditions.com - New girl tries kayaking 18-33", ReleaseMatch.Likely, "Title,SceneNumber,Studio")]
    [InlineData("Harbor Auditions 18-33 [02.08.2018]", ReleaseMatch.Likely, "SceneNumber,Studio,Date")]
    [InlineData("Harbor.Auditions.18-33.Ada.Byron.1080p", ReleaseMatch.Likely, "SceneNumber,Studio,Performer")]
    [InlineData("Harbor Auditions 18-33 Ada Byron", ReleaseMatch.Likely, "SceneNumber,Studio,Performer")]
    [InlineData("Harbor Auditions 18-33", ReleaseMatch.Other, "")]
    [InlineData("HarborAuditions.com - New girl tries kayaking 18-34", ReleaseMatch.Other, "")]
    public void TheNumberOfASceneTellsItFromTheOthersOfItsStudio(string title, ReleaseMatch match, string facts)
        => Assert.Equal((match, facts, null), Judged(Numbered, title));

    [Theory]
    [InlineData("Paper Boats in the Rain 2", "Northern Films - Paper Boats in the Rain 2 1080p", ReleaseMatch.Likely)]
    [InlineData("Paper Boats in the Rain 2", "Northern.Films.Paper.Boats.in.the.Rain.02.1080p", ReleaseMatch.Likely)]
    [InlineData("Paper Boats in the Rain 2", "Northern Films - Paper Boats in the Rain 1080p", ReleaseMatch.Likely)]
    [InlineData("Paper Boats in the Rain 2", "Northern Films - Paper Boats in the Rain 24 03 12", ReleaseMatch.Likely)]
    [InlineData("Paper Boats in the Rain 2", "Northern.Films.Paper.Boats.in.the.Rain.02.24.03.12.1080p", ReleaseMatch.Possible)]
    [InlineData("Paper Boats in the Rain 10", "Northern Films - Paper Boats in the Rain 10 24 03 12 1080p", ReleaseMatch.Possible)]
    [InlineData("Paper Boats in the Rain 2", "Northern Films - Paper Boats in the Rain 3 1080p", ReleaseMatch.Other)]
    [InlineData("Paper Boats in the Rain 12.03.2024", "Northern Films - Paper Boats in the Rain 3.12.2024 1080p", ReleaseMatch.Likely)]
    [InlineData("Paper Boats in the Rain - S2:E5", "Northern Films - Paper Boats in the Rain S02E05", ReleaseMatch.Likely)]
    [InlineData("Paper Boats in the Rain - S2:E5", "Northern Films - Paper Boats in the Rain - S2:E5", ReleaseMatch.Likely)]
    [InlineData("Paper Boats in the Rain - S2:E5", "Northern Films - Paper Boats in the Rain - S2:E6", ReleaseMatch.Other)]
    [InlineData("Paper Boats in the Rain - S2:E5", "Northern Films - Paper Boats in the Rain S03E05", ReleaseMatch.Other)]
    [InlineData("Paper Boats in the Rain - S2:E15", "Northern.Films.Paper.Boats.in.the.Rain.S02E15.24.03.12.1080p", ReleaseMatch.Likely)]
    [InlineData("Paper Boats in the Rain - S2:E15", "Northern.Films.Paper.Boats.in.the.Rain.S03E15.24.03.12.1080p", ReleaseMatch.Other)]
    public void AnotherPartOfTheSameTitleIsAnotherScene(string title, string release, ReleaseMatch match)
        => Assert.Equal(match, Judged(Boats with { Title = title }, release).Match);

    [Fact]
    public void ATitleThatNamesItsPerformerFitsNoReleaseWithoutOne()
    {
        var scene = Boats with { Title = "Ada Byron Folds Paper Boats" };

        Assert.Equal(ReleaseMatch.Other, Judged(scene, "Northern Films - Mary Jones folds paper boats").Match);
        Assert.Equal(ReleaseMatch.Likely, Judged(scene, "Northern Films - Ada Byron folds paper boats").Match);
    }

    [Theory]
    [InlineData("A name with nothing in it", SceneId, ReleaseMatch.Likely, "MatchedByWhisparr")]
    [InlineData("Northern Films - Paper Boats in the Rain", SceneId, ReleaseMatch.Likely, "MatchedByWhisparr,Title,Studio")]
    [InlineData("Northern Films - Paper Boats in the Rain", 7, ReleaseMatch.Possible, "Title,Studio")]
    [InlineData("A name with nothing in it", 7, ReleaseMatch.Other, "")]
    public void WhatWhisparrMatchedTheReleaseToCounts(string title, int matched, ReleaseMatch match, string facts)
        => Assert.Equal((match, facts, null), Judged(Boats, title, matched));

    [Theory]
    [InlineData(null, false)]
    [InlineData(SceneId, false)]
    [InlineData(7, true)]
    public void AReleaseWithAnotherDateAlsoSaysWhetherWhisparrMatchedItElsewhere(int? matched, bool elsewhere)
    {
        var judgement = Judge(Boats, "Northern Films - Paper Boats in the Rain [02.08.2018]", matched);

        Assert.Equal(
            (ReleaseMatch.Possible, "02.08.2018", elsewhere),
            (judgement.Match, judgement.OtherDate, judgement.MatchedToAnotherScene));
    }

    // Whisparr can have a scene with little in its record.
    [Fact]
    public void ASceneWithNoFactsFitsNothing()
        => Assert.Equal(
            ReleaseMatch.Other,
            Judged(new SceneToFind(SceneId, null, null, null, [], false), "Northern Films 24 03 12 Ada Byron").Match);

    private static (ReleaseMatch Match, string Facts, string? OtherDate) Judged(
        SceneToFind scene, string title, int? matched = null)
    {
        var judgement = Judge(scene, title, matched);
        return (judgement.Match, string.Join(',', judgement.Facts), judgement.OtherDate);
    }

    private static ReleaseJudgement Judge(SceneToFind scene, string title, int? matched)
        => new ReleaseFit(scene).Judge(new ReleaseOnInstance(
            "guid", 1, title, null, null, null, null, null, null, false, matched, [], [], []));
}
