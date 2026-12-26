using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Monitoring;

namespace WhisparrSync.Tests.Monitoring;

// The one line a run is reported by. A bare "0 imported by Whisparr." reads as a clean pass, so the
// reason has to be in it. Each sentence is written out here, because one composed from the source would
// agree with a sentence that changed.
public sealed class ReflectOwnedSummaryTests
{
    private const string Folder = "G:/Downloads/P";

    private const string Tried = "/data/Blue Harbor/scene 1.mp4";

    private static readonly Dictionary<string, ReflectOwnedRun> Runs = new()
    {
        ["0 imported by Whisparr."] = ReflectOwnedJob.Untaken,
        ["2 imported by Whisparr, 1 folder refused. Nothing under G:/Downloads/P was linked: Whisparr has no "
            + "file of the right size at /data/Blue Harbor/scene 1.mp4."]
            = Refused(FolderAgreementRefusal.NothingResolved) with { FilesAttached = 2, FoldersRefused = 1 },
        ["Nothing under G:/Downloads/P was linked: Whisparr has no file of the right size at "
            + "/data/Blue Harbor/scene 1.mp4. Nothing under H:/Second was linked: Whisparr has no root folder. "
            + "Add one in Whisparr's Settings → Media Management."]
            = ReflectOwnedJob.Untaken with
            {
                AddressRefusals =
                [
                    new(Folder, FolderAgreementRefusal.NothingResolved, [Tried, "/data/Blue Harbor/second.mp4"]),
                    new("H:/Second", FolderAgreementRefusal.InstanceDeclaresNoRoot, []),
                ],
            },
        ["Nothing under G:/Downloads/P was linked: Whisparr has a file of that size at more than one of the "
            + "paths Cove asked about, including /data/Blue Harbor/scene 1.mp4."]
            = Refused(FolderAgreementRefusal.MoreThanOneResolved),
        ["Nothing under G:/Downloads/P was linked: Cove has not scanned a video in that folder yet. Add one "
            + "video to it and scan the library."]
            = Refused(FolderAgreementRefusal.NoFileToProbeWith),
        ["Nothing under G:/Downloads/P was linked: Cove could not read Whisparr's answer about "
            + "/data/Blue Harbor/scene 1.mp4."]
            = Refused(FolderAgreementRefusal.ProbeCouldNotBeRead),

        // A folder in no library path names no path, and beside a count it speaks for some folders only.
        ["6,015 imported by Whisparr. Some folders were not linked: These folders are not in a Cove library "
            + "path."]
            = ReflectOwnedJob.Untaken with
            {
                FilesAttached = 6015,
                AddressRefusals = [new("", FolderAgreementRefusal.FolderUnderNoLibraryRoot, [])],
            },
        ["Nothing under G:/Downloads/P was linked: Whisparr has no file of the right size at "
            + "/data/Blue Harbor/scene 1.mp4. Some files were not linked: Whisparr has their scene under a "
            + "different root folder from the files. Nothing was copied. The job was cancelled."]
            = Refused(FolderAgreementRefusal.NothingResolved) with
            {
                Ending = RunEnding.Cancelled,
                EntriesLeftUnderAnotherRoot = 2,
            },
        ["Nothing under /data was linked: Cove cannot write inside that library path. Nothing under /data2 was "
            + "linked: Cove cannot write inside that library path."]
            = ReflectOwnedJob.Untaken with { RootsWithNoTree = ["/data", "/data2"] },
        ["1 folder created, 3 files linked, 3 imported by Whisparr. Nothing under /data2 was linked: Cove "
            + "cannot write inside that library path."]
            = ReflectOwnedJob.Untaken with
            {
                EntitiesGivenAFolder = 1,
                LinksMade = 3,
                FilesAttached = 3,
                RootsWithNoTree = ["/data2"],
            },
        ["0 imported by Whisparr, 4 links removed."] = ReflectOwnedJob.Untaken with { LinksRemoved = 4 },
        ["0 imported by Whisparr, 2 waiting for a later job."]
            = ReflectOwnedJob.Untaken with { LinksWaiting = 2 },
    };

    public static TheoryData<string> Lines => [.. Runs.Keys];

    [Theory]
    [MemberData(nameof(Lines))]
    public void ARunIsReportedByItsCountsAndThenByWhatItLeftUndone(string line)
        => Assert.Equal(line, ReflectOwnedJob.SummaryOf(Runs[line]));

    private static ReflectOwnedRun Refused(FolderAgreementRefusal refusal)
        => ReflectOwnedJob.Untaken with { FoldersNotAddressed = 1, AddressRefusals = [new(Folder, refusal, [Tried])] };
}
