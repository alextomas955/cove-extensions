using WhisparrSync.Jobs;
using WhisparrSync.Linking;

namespace WhisparrSync.Tests.Linking;

public sealed class LinkRunTests
{
    // Read off what the user is told, so a count that is left out of the total shows.
    [Fact]
    public void EveryCountOfAPartIsInTheTotalOfTheRun()
    {
        var part = new LinkRun
        {
            ScenesNotConfirmed = 2,
            ScenesRefused = 3,
            FilesAttached = 5,
            ScenesWithoutAnEntry = 6,
            NamesNotComposedHere = 7,
            LinksRemoved = 8,
            LinksWaiting = 9,
            ScenesUnmonitored = 18,
            ScenesExcluded = 19,
            ScenesNotChanged = 20,
            MoviesUnmonitored = 21,
            MoviesExcluded = 22,
            MoviesNotChanged = 23,
            FoldersCreated = 10,
            LinksMade = 11,
            LinksAlreadyThere = 12,
            LinksOnAnotherDevice = 13,
            LinksRefused = 14,
            FilesRefused = 15,
            FilesNotRead = 16,
            NoIdentifiedScene = true,
            PerformersListed = 17,
            PerformersNotAllListed = true,
        };

        Assert.Equal(
            "20 folders created, 46 files linked, 10 imported by Whisparr, 6 scenes refused by Whisparr, 4 scenes not confirmed by Whisparr, "
                + "30 not imported, "
                + "16 links removed, 18 waiting for a later job, 34 performers listed in Whisparr. "
                + "Some files were not linked. Their videos have no ID from the metadata source Whisparr uses. "
                + "Some files were not linked: they are on a different drive from the top of their library path. "
                + "Nothing was copied. "
                + "Some files were not linked: they are not on disk, or Cove cannot write to them. "
                + "Some files were not imported: Whisparr gave no quality for them. "
                + "Some files were not linked. Whisparr does not have their scenes. "
                + "Cove could not list every performer in Whisparr. The next Link my files run tries again. "
                + "Some files in the folders Whisparr was given were not put there by Cove, so they were left alone. "
                + "36 scenes and 42 movies unmonitored because you deleted their files. "
                + "38 scenes and 44 movies excluded because you deleted their files. "
                + "Whisparr did not change 40 scenes and 46 movies whose files you deleted. "
                + "The next sync tries again.",
            LinkSummary.Of(new LinkRun().Plus(part).Plus(part)));
    }

    [Fact]
    public void AStoppedPartStopsTheRunAndKeepsWhatWasLinked()
        => Assert.Equal(
            "4 imported by Whisparr, then cancelled.",
            LinkSummary.Of(
                new LinkRun { FilesAttached = 4 }.Plus(new LinkRun { Ending = RunEnding.Cancelled })));

    // Every scene in a library folder that Cove cannot write in meets the same refusal.
    [Fact]
    public void ALibraryFolderTwoPartsNameIsNamedOnce()
    {
        var part = new LinkRun
        {
            RootsWithNoTree = ["/data"],
            LibraryPathsWithNoRootFolder = ["/archive"],
        };

        var total = part.Plus(part).Plus(new LinkRun { RootsWithNoTree = ["/data2"] });

        Assert.Equal(["/data", "/data2"], total.RootsWithNoTree.Order(StringComparer.Ordinal));
        Assert.Equal(["/archive"], total.LibraryPathsWithNoRootFolder);
    }
}
