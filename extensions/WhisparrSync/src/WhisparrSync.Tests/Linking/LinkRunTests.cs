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
            ScenesUnmonitored = 18,
            ScenesExcluded = 19,
            ScenesNotChanged = 20,
            MoviesUnmonitored = 21,
            MoviesExcluded = 22,
            MoviesNotChanged = 23,
            FilesRefused = 15,
            FilesNotRead = 16,
            FilesNotOnDisk = 17,
            FilesInARootFolder = 18,
            FilesOfOldScenes = 24,
            NoIdentifiedScene = true,
            PerformersListed = 17,
            PerformersNotAllListed = true,
        };

        Assert.Equal(
            "10 files linked, 6 scenes refused by Whisparr, 4 scenes not confirmed by Whisparr, "
                + "30 files refused by Whisparr, 34 performers now shown in Whisparr. "
                + "Some files were not linked. Their videos have no ID from the metadata source Whisparr uses. "
                + "Some files were not linked: they are not on disk. "
                + "Some files were not linked: they are directly in a Whisparr root folder. Move each one into a folder. "
                + "Some files were not linked: Whisparr still has them for the scene that the video had before. "
                + "Some files were not linked: Whisparr gave no quality for them. "
                + "Some files were not linked. Whisparr does not have their scenes. "
                + "Cove could not list every performer in Whisparr. Select Sync my scenes to try again. "
                + "36 scenes and 42 movies unmonitored because you deleted their files. "
                + "38 scenes and 44 movies excluded because you deleted their files. "
                + "Whisparr did not change 40 scenes and 46 movies whose files you deleted. "
                + "The next sync tries again.",
            LinkSummary.Of(new LinkRun().Plus(part).Plus(part)));
    }

    [Fact]
    public void AFileThatWhisparrRecordedBeforeIsNotOneThatTheRunGaveIt()
    {
        var part = new LinkRun { FilesAttached = 3, FilesRecorded = 2 };

        Assert.Equal(2, part.Plus(part).FilesGiven);
    }

    [Fact]
    public void AStoppedPartStopsTheRunAndKeepsWhatWasLinked()
        => Assert.Equal(
            "4 files linked, then cancelled.",
            LinkSummary.Of(
                new LinkRun { FilesAttached = 4 }.Plus(new LinkRun { Ending = RunEnding.Cancelled })));

    // Every scene in a library folder that no root folder reaches meets the same refusal.
    [Fact]
    public void ALibraryFolderTwoPartsNameIsNamedOnce()
    {
        var part = new LinkRun { LibraryPathsWithNoRootFolder = ["/archive"] };

        var total = part.Plus(part).Plus(new LinkRun { LibraryPathsWithNoRootFolder = ["/data2"] });

        Assert.Equal(["/archive", "/data2"], total.LibraryPathsWithNoRootFolder);
    }
}
