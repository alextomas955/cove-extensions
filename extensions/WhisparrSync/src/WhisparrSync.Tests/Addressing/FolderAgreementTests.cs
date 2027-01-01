using WhisparrSync.Addressing;
using WhisparrSync.Paths;

namespace WhisparrSync.Tests.Addressing;

public sealed class FolderAgreementTests
{
    private const string CoveRoot = "D:/Media";

    private const string Sample = "D:/Media/Blue Harbor/scene.mp4";

    private const long SampleSize = 41;

    private static readonly string[] TwoInstanceRoots = ["/data", "/media"];

    // The library's own spelling covers the case where both systems reach one filesystem at one
    // path, and the one where Whisparr's root is below the Cove root. A rebuilt path names the file
    // in neither.
    [Fact]
    public void ASampleFileProducesOneCandidatePerDeclaredRootAndTheLibrarysOwnSpelling()
    {
        var reading = FolderAgreement.CandidatesFor(Sample, CoveRoot, TwoInstanceRoots, mapping: null);

        Assert.Null(reading.Refusal);
        Assert.Equal(
            ["/data/Blue Harbor/scene.mp4", "/media/Blue Harbor/scene.mp4", Sample],
            reading.Candidates);
    }

    // Both spellings name one file there, which would read as a file at two paths.
    [Theory]
    [InlineData(@"d:\media", "D:/Media", "d:/media")]
    [InlineData(@"\\nas\media", "//NAS/Media", "//nas/media")]
    public void OnWindowsARootInAnotherLetterCaseIsOneCandidate(string declared, string coveRoot, string spelled)
        => Assert.Equal(
            [spelled + "/Blue Harbor/scene.mp4"],
            FolderAgreement.CandidatesFor(coveRoot + "/Blue Harbor/scene.mp4", coveRoot, [declared], mapping: null)
                .Candidates);

    // Whisparr's root is inside the library, so a path rebuilt under that root repeats the segments
    // the root already carries. Only the library's own spelling names the file.
    [Fact]
    public void AnInstanceRootedInsideTheLibraryAgreesOnTheLibrarysOwnSpelling()
    {
        const string oneRoot = "/shared";
        const string sample = "/shared/media/Blue Harbor/scene.mp4";
        var reading = FolderAgreement.CandidatesFor(sample, oneRoot, ["/shared/media"], mapping: null);

        Assert.Equal(["/shared/media/media/Blue Harbor/scene.mp4", sample], reading.Candidates);

        var agreement = FolderAgreement.Resolve(
            sample,
            oneRoot,
            [
                new ProbedCandidate(reading.Candidates[0], new ProbedPath(false, null)),
                new ProbedCandidate(sample, new ProbedPath(true, SampleSize)),
            ],
            SampleSize);

        Assert.Null(agreement.Refusal);
        Assert.Equal(oneRoot, agreement.InstanceRoot);
        Assert.Equal(
            "/shared/media/Blue Harbor",
            FolderAgreement.Address("/shared/media/Blue Harbor", oneRoot, agreement.InstanceRoot!));
    }

    // The root is taken off the verified candidate. A search for a declared root that is a prefix
    // would need a tie-break where roots nest.
    [Fact]
    public void AVerifiedCandidateOfTheRightSizeAgreesOnItsOwnRoot()
    {
        var agreement = FolderAgreement.Resolve(
            Sample,
            CoveRoot,
            [
                Found("/data/Blue Harbor/scene.mp4", SampleSize),
                Absent("/media/Blue Harbor/scene.mp4"),
            ],
            SampleSize);

        Assert.Null(agreement.Refusal);
        Assert.Equal("/data", agreement.InstanceRoot);
    }

    [Fact]
    public void AFolderUnderTheAgreedRootIsAddressedByItsTail()
        => Assert.Equal(
            "/data/Blue Harbor", FolderAgreement.Address("D:\\Media\\Blue Harbor", CoveRoot, "/data"));

    // Many libraries hold files in the library root itself, where the path below it is empty and
    // not absent.
    [Theory]
    [InlineData(@"D:\Media")]
    [InlineData("D:/Media")]
    [InlineData("D:/Media/")]
    public void TheAgreedRootItselfIsAddressedAsTheInstanceRoot(string folder)
        => Assert.Equal("/data", FolderAgreement.Address(folder, CoveRoot, "/data"));

    [Fact]
    public void AFolderOutsideTheAgreedRootIsAddressedByNothing()
        => Assert.Null(FolderAgreement.Address("E:/Elsewhere/Blue Harbor", CoveRoot, "/data"));

    private static ProbedCandidate Found(string path, long size)
        => new(path, new ProbedPath(true, size));

    private static ProbedCandidate Absent(string path) => new(path, new ProbedPath(false, null));
}
