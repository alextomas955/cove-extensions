using Cove.Core.Interfaces;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;

namespace WhisparrSync.Tests.Linking;

public sealed class SyncSummaryTests
{
    private static readonly Dictionary<string, SyncSummary> Runs = new()
    {
        ["8 scenes added, 12 files linked, 3 performers now shown in Whisparr."]
            = new(RunEnding.Reached, 8, new LinkRun { FilesAttached = 12, PerformersListed = 3 }),
        ["1,200 scenes added."] = new(RunEnding.Reached, 1200, new LinkRun { ScenesMoved = 1200 }),
        ["Whisparr already has all your scenes and files."]
            = new(RunEnding.Reached, 0, new LinkRun { FilesAttached = 12, FilesRecorded = 12 }),
        ["Whisparr already has all your scenes and files. 2 performers now shown in Whisparr."]
            = new(RunEnding.Reached, 0, new LinkRun { FilesAttached = 12, FilesRecorded = 12, PerformersListed = 2 }),
        ["Nothing was added. 2 scenes moved to another folder."]
            = new(RunEnding.Reached, 0, new LinkRun { FilesAttached = 2, FilesRecorded = 2, ScenesMoved = 2 }),
        ["1 scene added, 1 file linked, 3 skipped (excluded)."]
            = new(RunEnding.Reached, 1, new LinkRun { FilesAttached = 1, ScenesWithoutAnEntry = 3 })
            {
                Skipped = (3, "skipped (excluded)"),
            },
        ["Nothing was added.\nSome files were not linked, because Whisparr does not have their scenes."]
            = new(RunEnding.Reached, 0, new LinkRun { ScenesWithoutAnEntry = 1 }),
        ["1 scene added, 1 file linked, 2 skipped (no StashDB ID).\nSome files were not linked, because they are not on disk."]
            = new(
                RunEnding.Reached,
                1,
                new LinkRun { FilesAttached = 1, FilesNotOnDisk = 1, NoIdentifiedScene = true, ScenesWithoutAnEntry = 1 })
            {
                Skipped = (2, "skipped (no StashDB ID)"),
            },
        ["8 scenes added.\nNo files were linked. Cove could not read Whisparr's root folders."]
            = new(RunEnding.Reached, 8, LinkRun.RootsUnread),
        ["8 scenes added, 9 files linked.\nNothing under D:/Videos was linked: Cove did not find this folder in Whisparr. "
            + "It looked for /media/a.mp4. Enter the folder's path in Settings → Extensions → Whisparr Sync.\n"
            + "Some files were not linked, because they are not on disk."]
            = new(
                RunEnding.Reached,
                8,
                new LinkRun
                {
                    FilesAttached = 9,
                    FilesNotOnDisk = 1,
                    AddressRefusals =
                        [new("D:/Videos", FolderAgreementRefusal.NothingResolved, ["/media/a.mp4"])],
                }),
        ["0 scenes added, 3 files linked.\nWhisparr has no root folder for /films. Add one in Whisparr's "
            + "Settings → Media Management."]
            = new(RunEnding.Reached, 0, new LinkRun { FilesAttached = 3, LibraryPathsWithNoRootFolder = ["/films"] })
            {
                NotAddedBecause = [new Refusal(RefusalKind.NoRootFolderInThisLibraryPath, LibraryPath: "/films")],
            },
        ["0 scenes added, 3 files linked.\nNothing under D:/Videos was linked: Cove did not find this folder in Whisparr. "
            + "It looked for /media/a.mp4. Enter the folder's path in Settings → Extensions → Whisparr Sync."]
            = WhereNoAddWasPossible(
                new FolderAddressRefusal("D:/Videos", FolderAgreementRefusal.NothingResolved, ["/media/a.mp4"])),
        ["0 scenes added, 3 files linked.\nCove does not know where the video folder is in Whisparr. See \"Library "
            + "paths\" in Settings → Extensions → Whisparr Sync.\n"
            + "Some folders were not linked: These folders are not in a Cove library path."]
            = WhereNoAddWasPossible(
                new FolderAddressRefusal(string.Empty, FolderAgreementRefusal.FolderUnderNoLibraryRoot, [])),
        ["0 scenes added, 2 not confirmed by Whisparr."]
            = new(RunEnding.Reached, 0, new LinkRun { ScenesNotConfirmed = 1 }) { NotConfirmed = 1 },
        ["1 scene added, 3 files linked, 3 refused by Whisparr. The reason is in Whisparr's System → Log Files."]
            = new(RunEnding.Reached, 1, new LinkRun { FilesAttached = 3, FilesRefused = 1, ScenesRefused = 1 })
            {
                Refused = 1,
            },
        ["1 scene added, 1 studio refused by Whisparr. The reason is in Whisparr's System → Log Files.\n"
            + "Some files were not linked, because they are not on disk."]
            = new(RunEnding.Reached, 1, new LinkRun { FilesNotOnDisk = 1 })
            {
                Entities = [(1, "studio refused by Whisparr")],
                EntitiesRefused = 1,
            },
        ["5 scenes added, 6 files linked, then cancelled."]
            = new(RunEnding.Cancelled, 5, new LinkRun { FilesAttached = 6 }) { NotLinkedBecause = "The job was cancelled." },
        ["Nothing was added. The job was cancelled."] = new(RunEnding.Cancelled, 0, new LinkRun()),
        ["31 scenes added, 96 files linked, 2 scenes skipped (excluded), 1 studio skipped (not in Whisparr), "
            + "then Whisparr stopped answering. Check that Whisparr is running."]
            = new(RunEnding.StoppedAnswering, 31, new LinkRun { FilesAttached = 96 })
            {
                Skipped = (2, "skipped (excluded)"),
                Entities = [(1, "studio skipped (not in Whisparr)"), (0, "studios refused by Whisparr")],
            },
    };

    private static SyncSummary WhereNoAddWasPossible(FolderAddressRefusal notLinked)
        => new(RunEnding.Reached, 0, new LinkRun { FilesAttached = 3, AddressRefusals = [notLinked] })
        {
            NotAddedBecause = [RefusalKind.NoAgreedRootForThisEntity],
        };

    public static TheoryData<string> Lines => [.. Runs.Keys];

    [Theory]
    [MemberData(nameof(Lines))]
    public void TheLineStatesTheScenesThenTheFilesThenWhatWasLeft(string line)
        => Assert.Equal(line, Runs[line].ToString());

    // The page marks the line by it.
    [Theory]
    [InlineData("8 scenes added, 12 files linked, 3 performers now shown in Whisparr.", JobUnitOutcome.Succeeded)]
    [InlineData(
        "Whisparr already has all your scenes and files. 2 performers now shown in Whisparr.",
        JobUnitOutcome.Succeeded)]
    [InlineData("1 scene added, 1 file linked, 3 skipped (excluded).", JobUnitOutcome.Skipped)]
    [InlineData(
        "Nothing was added.\nSome files were not linked, because Whisparr does not have their scenes.",
        JobUnitOutcome.Failed)]
    [InlineData("0 scenes added, 2 not confirmed by Whisparr.", JobUnitOutcome.Failed)]
    public void ARunThatLeftFilesOutHasFailedWorkAndOneThatSkippedScenesHasSkippedWork(
        string line, JobUnitOutcome outcome)
        => Assert.Equal(outcome, Runs[line].Outcome);
}
