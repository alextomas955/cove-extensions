using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;

namespace WhisparrSync.Tests.Linking;

// A bare "0 imported by Whisparr." reads as a clean pass, so the reason has to be in the line. Each
// sentence is written out, because one composed from the source would agree with a sentence that
// changed.
public sealed class LinkSummaryTests
{
    private const string Folder = "D:/Media";

    private const string Tried = "/data/Blue Harbor/scene 1.mp4";

    private static readonly Dictionary<string, LinkRun> Runs = new()
    {
        ["0 imported by Whisparr."] = new LinkRun(),
        ["2 imported by Whisparr, 1 scene not confirmed by Whisparr. Nothing under D:/Media was linked: "
            + "Whisparr has no file of the right size at /data/Blue Harbor/scene 1.mp4."]
            = Refused(FolderAgreementRefusal.NothingResolved) with { FilesAttached = 2, ScenesNotConfirmed = 1 },
        ["Nothing under D:/Media was linked: Whisparr has no file of the right size at "
            + "/data/Blue Harbor/scene 1.mp4. Nothing under E:/Second was linked: Whisparr has no root folder. "
            + "Add one in Whisparr's Settings → Media Management."]
            = new LinkRun
            {
                AddressRefusals =
                [
                    new(Folder, FolderAgreementRefusal.NothingResolved, [Tried, "/data/Blue Harbor/second.mp4"]),
                    new("E:/Second", FolderAgreementRefusal.InstanceDeclaresNoRoot, []),
                ],
            },
        ["Nothing under D:/Media was linked: Whisparr has a file of that size at more than one of the "
            + "paths Cove asked about, including /data/Blue Harbor/scene 1.mp4."]
            = Refused(FolderAgreementRefusal.MoreThanOneResolved),
        ["Nothing under D:/Media was linked: Cove has not scanned a video in that folder yet. Add one "
            + "video to it and scan the library."]
            = Refused(FolderAgreementRefusal.NoFileToProbeWith),
        ["Nothing under D:/Media was linked: Cove could not read Whisparr's answer about "
            + "/data/Blue Harbor/scene 1.mp4."]
            = Refused(FolderAgreementRefusal.ProbeCouldNotBeRead),

        // A folder in no library path names no path, and beside a count it speaks for some folders only.
        ["6,015 imported by Whisparr. Some folders were not linked: These folders are not in a Cove library "
            + "path."]
            = new LinkRun
            {
                FilesAttached = 6015,
                AddressRefusals = [new("", FolderAgreementRefusal.FolderUnderNoLibraryRoot, [])],
            },
        ["Nothing under D:/Media was linked: Whisparr has no file of the right size at "
            + "/data/Blue Harbor/scene 1.mp4. The job was cancelled."]
            = Refused(FolderAgreementRefusal.NothingResolved) with { Ending = RunEnding.Cancelled },
        ["Nothing under /data was linked: Cove cannot write inside that library path. Nothing under /data2 was "
            + "linked: Cove cannot write inside that library path."]
            = new LinkRun { RootsWithNoTree = ["/data", "/data2"] },
        ["1 folder created, 3 files linked, 3 imported by Whisparr. Nothing under /data2 was linked: Cove "
            + "cannot write inside that library path."]
            = new LinkRun
            {
                FoldersCreated = 1,
                LinksMade = 3,
                FilesAttached = 3,
                RootsWithNoTree = ["/data2"],
            },
        ["No files were linked. Cove could not read Whisparr's root folders."] = LinkRun.RootsUnread,
        ["2 files linked, 2 imported by Whisparr. Some files were not linked. Cove could not read Whisparr's "
            + "root folders."]
            = LinkRun.RootsUnread.Plus(new LinkRun { LinksMade = 2, FilesAttached = 2 }),
        ["0 imported by Whisparr, 1 not imported. Some files were not imported: Whisparr gave no quality for them."]
            = new LinkRun { FilesRefused = 1, FilesNotRead = 1 },
        ["0 imported by Whisparr, 4 links removed."] = new LinkRun { LinksRemoved = 4 },
        ["0 imported by Whisparr, 2 waiting for a later job."]
            = new LinkRun { LinksWaiting = 2 },
        ["0 imported by Whisparr, 6 links removed. 6 scenes excluded because you deleted their files."]
            = new LinkRun { LinksRemoved = 6, ScenesExcluded = 6 },
        ["0 imported by Whisparr, 4 links removed. 4 scenes unmonitored because you deleted their files. "
            + "Whisparr did not change 2 more. The next sync tries again."]
            = new LinkRun { LinksRemoved = 4, ScenesUnmonitored = 4, ScenesNotChanged = 2 },
        ["0 imported by Whisparr. 4 scenes and 1 movie unmonitored because you deleted their files."]
            = new LinkRun { ScenesUnmonitored = 4, MoviesUnmonitored = 1 },
        ["0 imported by Whisparr. 2 movies excluded because you deleted their files. "
            + "Whisparr did not change 1 more. The next sync tries again."]
            = new LinkRun { MoviesExcluded = 2, MoviesNotChanged = 1 },
        ["0 imported by Whisparr. 1 scene unmonitored because you deleted its file. "
            + "Whisparr did not change 1 movie whose file you deleted. The next sync tries again."]
            = new LinkRun { ScenesUnmonitored = 1, MoviesNotChanged = 1 },
        ["0 imported by Whisparr, 3 links removed. 2 scenes unmonitored because their videos have another ID now. "
            + "Whisparr can still have a file for 2 old scenes. The next sync tries again."]
            = new LinkRun { LinksRemoved = 3, OldScenes = 4, OldScenesUnmonitored = 2, OldScenesLeft = 2 },
    };

    public static TheoryData<string> Lines => [.. Runs.Keys];

    [Theory]
    [MemberData(nameof(Lines))]
    public void ARunIsReportedByItsCountsAndThenByWhatItLeftUndone(string line)
        => Assert.Equal(line, LinkSummary.Of(Runs[line]));

    private static LinkRun Refused(FolderAgreementRefusal refusal)
        => new LinkRun { AddressRefusals = [new(Folder, refusal, [Tried])] };
}
