using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;

namespace WhisparrSync.Tests.Linking;

// A bare "0 files linked." reads as a clean pass, so the reason has to be in the line. Each
// sentence is written out, because one composed from the source would agree with a sentence that
// changed.
public sealed class LinkSummaryTests
{
    [Fact]
    public void AnUnmonitoredSceneIsNamedAlsoWhereTheRunHasNoOtherReason()
        => Assert.Equal(
            "0 files linked. 1 scene unmonitored because Whisparr cannot use its file where it is now.",
            LinkSummary.OfMovedFiles(new LinkRun { ScenesOutOfReach = 1 }));

    private const string EnterThePath = " Enter the folder's path in Settings → Extensions → Whisparr Sync.";

    private const string Folder = "D:/Media";

    private const string Tried = "/data/Blue Harbor/scene 1.mp4";

    private static readonly Dictionary<string, LinkRun> Runs = new()
    {
        ["0 files linked."] = new LinkRun(),
        ["2 files linked, 1 scene not confirmed by Whisparr. Nothing under D:/Media was linked: "
            + "Cove did not find this folder in Whisparr. It looked for /data/Blue Harbor/scene 1.mp4." + EnterThePath]
            = Refused(FolderAgreementRefusal.NothingResolved) with { FilesAttached = 2, ScenesNotConfirmed = 1 },
        ["Nothing under D:/Media was linked: Cove did not find this folder in Whisparr. It looked for "
            + "/data/Blue Harbor/scene 1.mp4." + EnterThePath + " Nothing under E:/Second was linked: Whisparr has no root folder. "
            + "Add one in Whisparr's Settings → Media Management."]
            = new LinkRun
            {
                AddressRefusals =
                [
                    new(Folder, FolderAgreementRefusal.NothingResolved, [Tried, "/data/Blue Harbor/second.mp4"]),
                    new("E:/Second", FolderAgreementRefusal.InstanceDeclaresNoRoot, []),
                ],
            },
        ["Nothing under D:/Media was linked: Cove did not find this folder in Whisparr." + EnterThePath]
            = new LinkRun { AddressRefusals = [new(Folder, FolderAgreementRefusal.NothingResolved, [])] },
        ["Nothing under D:/Media was linked: Cove found this folder at more than one path in Whisparr." + EnterThePath]
            = Refused(FolderAgreementRefusal.MoreThanOneResolved),
        ["Nothing under D:/Media was linked: Cove has not scanned a video in that folder yet. Add one "
            + "video to it and scan the library."]
            = Refused(FolderAgreementRefusal.NoFileToProbeWith),
        ["Nothing under D:/Media was linked: Cove cannot find its newest videos on disk. Connect the "
            + "drive. If the videos are gone, add one video and scan the library. Then run this again."]
            = Refused(FolderAgreementRefusal.NoFileOnDisk),
        ["Nothing under D:/Media was linked: Cove could not read Whisparr's answer about "
            + "/data/Blue Harbor/scene 1.mp4."]
            = Refused(FolderAgreementRefusal.ProbeCouldNotBeRead),

        // A folder in no library path names no path, and beside a count it speaks for some folders only.
        ["6,015 files linked. Some folders were not linked: These folders are not in a Cove library "
            + "path."]
            = new LinkRun
            {
                FilesAttached = 6015,
                AddressRefusals = [new("", FolderAgreementRefusal.FolderUnderNoLibraryRoot, [])],
            },
        ["Nothing under D:/Media was linked: Cove did not find this folder in Whisparr. It looked for "
            + "/data/Blue Harbor/scene 1.mp4." + EnterThePath + " The job was cancelled."]
            = Refused(FolderAgreementRefusal.NothingResolved) with { Ending = RunEnding.Cancelled },
        ["No files were linked. Cove could not read Whisparr's root folders."] = LinkRun.RootsUnread,
        ["2 files linked. Some files were not linked. Cove could not read Whisparr's "
            + "root folders."]
            = LinkRun.RootsUnread.Plus(new LinkRun { FilesAttached = 2 }),
        ["0 files linked, 1 file refused by Whisparr. Some files were not linked, because Whisparr gave no quality for them."]
            = new LinkRun { FilesRefused = 1, FilesNotRead = 1 },
        ["Some files were not linked, because they are not on disk."] = new LinkRun { FilesNotOnDisk = 1 },
        ["1 file linked. Some files were not linked, because they are directly in a Whisparr root folder. "
            + "Move the files in a root folder into a subfolder."]
            = new LinkRun { FilesAttached = 1, FilesInARootFolder = 1 },
        ["Some files were not linked, because they are not on disk or Whisparr gave no quality for them."]
            = new LinkRun { FilesNotOnDisk = 1, FilesNotRead = 1 },
        ["Some files were not linked, because they are not on disk, they are directly in a Whisparr root folder, or "
            + "Whisparr gave no quality for them. Move the files in a root folder into a subfolder."]
            = new LinkRun { FilesNotOnDisk = 1, FilesInARootFolder = 1, FilesNotRead = 1 },
        ["0 files linked. 6 scenes excluded because you deleted their files."]
            = new LinkRun { ScenesExcluded = 6 },
        ["0 files linked. 4 scenes unmonitored because you deleted their files. "
            + "Whisparr did not change 2 more. The next sync tries again."]
            = new LinkRun { ScenesUnmonitored = 4, ScenesNotChanged = 2 },
        ["0 files linked. 4 scenes and 1 movie unmonitored because you deleted their files."]
            = new LinkRun { ScenesUnmonitored = 4, MoviesUnmonitored = 1 },
        ["0 files linked. 2 movies excluded because you deleted their files. "
            + "Whisparr did not change 1 more. The next sync tries again."]
            = new LinkRun { MoviesExcluded = 2, MoviesNotChanged = 1 },
        ["0 files linked. 1 scene unmonitored because you deleted its file. "
            + "Whisparr did not change 1 movie whose file you deleted. The next sync tries again."]
            = new LinkRun { ScenesUnmonitored = 1, MoviesNotChanged = 1 },
        ["0 files linked. 2 scenes unmonitored because their videos have another ID now. "
            + "Whisparr can still have a file for 2 old scenes. The next sync tries again."]
            = new LinkRun { OldScenes = 4, OldScenesUnmonitored = 2, OldScenesLeft = 2 },
    };

    public static TheoryData<string> Lines => [.. Runs.Keys];

    [Theory]
    [MemberData(nameof(Lines))]
    public void ARunIsReportedByItsCountsAndThenByWhatItLeftUndone(string line)
        => Assert.Equal(line, LinkSummary.Of(Runs[line]));

    private static LinkRun Refused(FolderAgreementRefusal refusal)
        => new LinkRun { AddressRefusals = [new(Folder, refusal, [Tried])] };
}
