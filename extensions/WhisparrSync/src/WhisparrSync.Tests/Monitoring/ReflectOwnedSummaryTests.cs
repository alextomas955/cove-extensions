using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;

namespace WhisparrSync.Tests.Monitoring;

// A run that reached the instance for nothing has both counts at zero, and "0 imported by Whisparr."
// reads as a clean pass over every folder. This line is the only place the run is reported, so the
// reason has to be in it. Every expected sentence is transcribed by hand: one composed from the
// member under test would agree with a sentence that changed underneath it.
public sealed class ReflectOwnedSummaryTests
{
    // Cove's root and the path the instance was asked about are spelled for different machines, so
    // a summary that echoed one for the other is visible here.
    private const string CoveRoot = "G:/Downloads/P";

    private const string Tried = "/data/Blue Harbor/scene 1.mp4";

    private const string Under = "Nothing under " + CoveRoot + " was linked: ";

    [Fact]
    public void ARunThatAddressedNothingReportsTheReasonRatherThanACountOfZero()
    {
        var line = ReflectOwnedJob.SummaryOf(
            Run(0, 0, Refused(FolderAgreementRefusal.NothingResolved)));

        Assert.Equal(Under + "Whisparr has no file of the right size at " + Tried + ".", line);
    }

    [Fact]
    public void ARunThatLinkedSomeAndCouldNotAddressTheRestReportsBoth()
    {
        var line = ReflectOwnedJob.SummaryOf(
            Run(2, 1, Refused(FolderAgreementRefusal.NothingResolved)));

        Assert.Equal(
            "2 imported by Whisparr, 1 folder refused. " + Under + "Whisparr has no file of the right size at " + Tried + ".", line);
    }

    [Fact]
    public void ARunThatAddressedEveryFolderKeepsItsCounts()
        => Assert.Equal("0 imported by Whisparr.", ReflectOwnedJob.SummaryOf(Run(0, 0)));

    // A folder holding files this product did not put there is the state a reader may have to act
    // on: a download it could not place in the library stays there and is reported on every run.
    // The line says nothing was removed and names no file.
    [Fact]
    public void ARunThatFoundFilesItDidNotPutThereSaysSoBesideItsCounts()
        => Assert.Equal(
            "2 imported by Whisparr. Some files in the folders Whisparr was given were "
                + "not put there by Cove, so they were left alone.",
            ReflectOwnedJob.SummaryOf(
                new ReflectOwnedRun(
                    ReflectOwnedRunOutcome.Completed,
                    1,
                    0,
                    FilesAttached: 2,
                    NamesNotComposedHere: 3)));

    // A reader whose files were all left unattached is told so. A bare zero beside no reason reads
    // as an entity that held nothing worth linking.
    [Fact]
    public void ARunWhoseScenesWhisparrHoldsNoEntryForSaysWhyRatherThanOnlyZero()
        => Assert.Equal(
            "Some files were not linked. Whisparr does not have their scenes.",
            ReflectOwnedJob.SummaryOf(
                new ReflectOwnedRun(ReflectOwnedRunOutcome.Completed, 0, 0, ScenesWithoutAnEntry: 4)));

    [Fact]
    public void ARunThatFoundNoIdentifiedSceneSaysSoRatherThanOnlyZero()
        => Assert.Equal(
            "Some files were not linked. Their videos have no ID from the metadata source "
                + "Whisparr uses.",
            ReflectOwnedJob.SummaryOf(
                new ReflectOwnedRun(ReflectOwnedRunOutcome.Completed, 0, 0, NoIdentifiedScene: true)));

    // A root is an operator's own small set; the paths under it are not, so the line carries at
    // most one path per root.
    [Fact]
    public void ARunReportingTwoRootsNamesEachOnceAndOnePathUnderEach()
    {
        var line = ReflectOwnedJob.SummaryOf(Run(
            0,
            0,
            new FolderAddressRefusal(
                CoveRoot,
                FolderAgreementRefusal.NothingResolved,
                [Tried, "/data/Blue Harbor/second.mp4"]),
            new FolderAddressRefusal(
                "H:/Second", FolderAgreementRefusal.InstanceDeclaresNoRoot, [])));

        Assert.Equal(
            Under + "Whisparr has no file of the right size at " + Tried + ". "
                + "Nothing under H:/Second was linked: "
                + "Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.",
            line);
    }

    [Theory]
    [InlineData(
        FolderAgreementRefusal.NothingResolved,
        "Whisparr has no file of the right size at " + Tried + ".")]
    [InlineData(
        FolderAgreementRefusal.MoreThanOneResolved,
        "Whisparr has a file of that size at more than one of the paths Cove asked about, "
            + "including " + Tried + ".")]
    [InlineData(
        FolderAgreementRefusal.InstanceDeclaresNoRoot,
        "Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.")]
    [InlineData(
        FolderAgreementRefusal.NoFileToProbeWith,
        "Cove has not scanned a video in that folder yet. Add one video to it and scan the library.")]
    [InlineData(
        FolderAgreementRefusal.ProbeCouldNotBeRead,
        "Cove could not read Whisparr's answer about " + Tried + ".")]
    [InlineData(
        FolderAgreementRefusal.FolderUnderNoLibraryRoot,
        "These folders are not in a Cove library path.")]
    public void EachReasonAFolderCannotBeAddressedHasItsOwnSentence(
        FolderAgreementRefusal refusal, string because)
        => Assert.Equal(Under + because, ReflectOwnedJob.SummaryOf(Run(0, 0, Refused(refusal))));

    // An instance that cannot be asked answers for every folder at once, so there is no one library
    // root to name. A library run links most of its folders and still meets folders under no
    // library root, so the refusal names no root: read as a statement about the run it would
    // contradict the count in front of it.
    [Fact]
    public void ARunThatLinkedFilesDoesNotThenSayNothingCouldBeLinked()
    {
        var line = ReflectOwnedJob.SummaryOf(Run(
            6015,
            0,
            new FolderAddressRefusal(
                string.Empty, FolderAgreementRefusal.FolderUnderNoLibraryRoot, [])));

        Assert.StartsWith("6,015 imported by Whisparr.", line, StringComparison.Ordinal);
        Assert.DoesNotContain("Nothing was linked", line, StringComparison.Ordinal);
        Assert.Contains("Some folders were not linked", line, StringComparison.Ordinal);
    }

    // The figure is files. A run linking many files from few folders states the files, because the
    // count beside it is scenes and a reader compares the two.
    [Fact]
    public void TheCountStatesFilesRatherThanTheFoldersTheyCameFrom()
        => Assert.StartsWith(
            "2 imported by Whisparr.", ReflectOwnedJob.SummaryOf(Run(2, 0)), StringComparison.Ordinal);

    [Fact]
    public void AStoppedRunThatAddressedNothingStillSaysItWasStopped()
    {
        var run = new ReflectOwnedRun(
            ReflectOwnedRunOutcome.Cancelled,
            0,
            0,
            1,
            [Refused(FolderAgreementRefusal.NothingResolved)]);

        Assert.EndsWith(" The job was cancelled.", ReflectOwnedJob.SummaryOf(run), StringComparison.Ordinal);
    }

    [Fact]
    public void ARunThatLeftEveryFileUnderAnotherRootReportsTheReasonRatherThanACountOfZero()
    {
        var line = ReflectOwnedJob.SummaryOf(LeftUnderAnotherRoot(0, 0, 3));

        Assert.Equal(
            "Some files were not linked: Whisparr has their scene under a different root folder "
                + "from the files. Nothing was copied.",
            line);
    }

    [Fact]
    public void ARunThatLinkedSomeAndLeftOthersUnderAnotherRootReportsBoth()
        => Assert.Equal(
            "2 imported by Whisparr, 1 folder refused. Some files were not linked: Whisparr has "
                + "their scene under a different root folder from the files. Nothing was copied.",
            ReflectOwnedJob.SummaryOf(LeftUnderAnotherRoot(2, 1, 4)));

    [Fact]
    public void ARunWithBothReasonsReportsTheRootItCouldNotAddressAndThenWhatItLeftOut()
        => Assert.Equal(
            Under + "Whisparr has no file of the right size at " + Tried + ". "
                + "Some files were not linked: Whisparr has their scene under a different root "
                + "folder from the files. Nothing was copied.",
            ReflectOwnedJob.SummaryOf(
                new ReflectOwnedRun(
                    ReflectOwnedRunOutcome.Completed,
                    0,
                    0,
                    1,
                    [Refused(FolderAgreementRefusal.NothingResolved)],
                    2)));

    // The figure the whole capability exists to move, beside the one a reader compares it against.
    [Fact]
    public void ARunStatesHowManyEntitiesGotAFolderAndHowManyFilesWereLinked()
    {
        var line = ReflectOwnedJob.SummaryOf(
            Completed with { EntitiesGivenAFolder = 12, LinksMade = 31, FilesAttached = 31 });

        Assert.Equal(
            "12 folders created, 31 files linked, 31 imported by Whisparr.",
            line);
    }

    // A name taken back freed a file's bytes, so it is stated whatever else the run did.
    [Fact]
    public void ARunThatTookNamesBackSaysHowMany()
        => Assert.Equal(
            "0 imported by Whisparr, 4 links removed.",
            ReflectOwnedJob.SummaryOf(Completed with { LinksRemoved = 4 }));

    [Fact]
    public void ARunThatLeftNamesWaitingSaysHowMany()
        => Assert.Equal(
            "0 imported by Whisparr, 2 waiting for a later job.",
            ReflectOwnedJob.SummaryOf(Completed with { LinksWaiting = 2 }));

    // What was linked before the stop stays linked, so the line reports it and reads as stopped
    // rather than as a run that refused everything.
    [Fact]
    public void ARunStoppedPartWayReportsWhatItDidAndReadsAsStopped()
    {
        var line = ReflectOwnedJob.SummaryOf(
            Completed with
            {
                Outcome = ReflectOwnedRunOutcome.Cancelled,
                EntitiesGivenAFolder = 1,
                LinksMade = 2,
                FilesAttached = 2,
            });

        Assert.Equal(
            "1 folder created, 2 files linked, 2 imported by Whisparr, "
                + "then cancelled.",
            line);
    }

    // One line per library root however many entities sat under it, and each root is named: which
    // one cannot be written inside is the whole of what a reader has to act on.
    [Fact]
    public void ARunThatCouldBuildUnderNoRootNamesEachRootOnce()
    {
        var line = ReflectOwnedJob.SummaryOf(
            Completed with { RootsWithNoTree = ["/data", "/data2"] });

        Assert.Equal(
            "Nothing under /data was linked: Cove cannot write inside that library path. "
                + "Nothing under /data2 was linked: Cove cannot write inside that library path.",
            line);
    }

    [Fact]
    public void ARootThatRefusedBesideALinkedCountIsStatedBesideIt()
    {
        var line = ReflectOwnedJob.SummaryOf(
            Completed with
            {
                EntitiesGivenAFolder = 1,
                LinksMade = 3,
                FilesAttached = 3,
                RootsWithNoTree = ["/data2"],
            });

        Assert.Equal(
            "1 folder created, 3 files linked, 3 imported by Whisparr. "
                + "Nothing under /data2 was linked: Cove cannot write inside that library path.",
            line);
    }

    // A hard link cannot cross a filesystem, and the act a caller reaches for instead is a copy. A
    // reader is told rather than left with an entity whose files the instance never records.
    [Fact]
    public void ARunThatMetFilesOnAnotherDriveSaysSoAndSaysNothingWasCopied()
        => Assert.Equal(
            "1 file linked, 1 imported by Whisparr. Some files were not linked: they "
                + "are on a different drive from the studio's or performer's folder. Nothing was "
                + "copied.",
            ReflectOwnedJob.SummaryOf(
                Completed with
                {
                    LinksMade = 1,
                    FilesAttached = 1,
                    LinksOnAnotherDevice = 2,
                }));

    [Fact]
    public void ARunWhoseLinkedFilesWhisparrReadNoQualityForSaysWhyTheyWereNotImported()
        => Assert.Equal(
            "2 files linked, 0 imported by Whisparr. Some files were not imported: Whisparr gave no "
                + "quality for them.",
            ReflectOwnedJob.SummaryOf(Completed with { LinksMade = 2, FilesNotRead = 2 }));

    private static ReflectOwnedRun Completed { get; } =
        new(ReflectOwnedRunOutcome.Completed, 0, 0);

    // The figure the line states is files. A folder count travels with it because a file is only
    // attached as part of one, and the two are not interchangeable in the sentence.
    private static ReflectOwnedRun LeftUnderAnotherRoot(int filesAttached, int refused, int left)
        => new(
            ReflectOwnedRunOutcome.Completed,
            filesAttached > 0 ? 1 : 0,
            refused,
            EntriesLeftUnderAnotherRoot: left,
            FilesAttached: filesAttached);

    private static FolderAddressRefusal Refused(FolderAgreementRefusal refusal)
        => new(CoveRoot, refusal, [Tried]);

    private static ReflectOwnedRun Run(
        int filesAttached, int refused, params FolderAddressRefusal[] unaddressed)
        => new(
            ReflectOwnedRunOutcome.Completed,
            filesAttached > 0 ? 1 : 0,
            refused,
            FoldersNotAddressed: unaddressed.Length,
            AddressRefusals: unaddressed,
            FilesAttached: filesAttached);
}
