using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Addressing;

// Driven over doubles for the library side and a recording transport for the instance side, so
// the probe count and the paths asked about are read off the requests that left rather than off a
// call log a double kept.
public sealed class FolderAddressPortTests
{
    private const string CoveRoot = "G:/Downloads/P";

    private const string Sample = "G:/Downloads/P/Blue Harbor/scene.mp4";

    private const long SampleSize = 41;

    private static readonly Uri Address = new("http://whisparr:6969");

    private const string Key = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";

    // The size matches SampleSize. A different one stops the candidate resolving.
    private const string HoldingTheSample = """
        {"parent":"/data/","directories":[],
         "files":[{"path":"/data/Blue Harbor/scene.mp4","name":"scene.mp4","size":41,"type":"file"}]}
        """;

    private const string HoldingAnotherLength = """
        {"parent":"/data/","directories":[],
         "files":[{"path":"/data/Blue Harbor/scene.mp4","name":"scene.mp4","size":42,"type":"file"}]}
        """;

    private const string HoldingADirectory = """
        {"parent":"/data/","directories":[{"path":"/data/Blue Harbor/scene.mp4","name":"scene.mp4"}],
         "files":[]}
        """;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AFolderUnderAnAgreedRootIsAddressedAsTheInstanceSpellsIt()
    {
        var (port, handler) = Over(HoldingTheSample, ["/data"]);

        var addressed = await port.AddressAsync(
            Target(handler), "G:\\Downloads\\P\\Blue Harbor", TestCt);

        Assert.Null(addressed.Refusal);
        Assert.Equal("/data/Blue Harbor", addressed.InstancePath);
        Assert.Equal(CoveRoot, addressed.CoveRoot);
    }

    // Whisparr on Windows lists nothing for a folder asked about with forward slashes, and refuses
    // to add a scene under one.
    [Theory]
    [InlineData("E:\\media")]
    [InlineData("\\\\nas\\media")]
    public async Task AWindowsInstanceIsAskedAndAnsweredInItsOwnSeparators(string root)
    {
        var listing = new JsonObject
        {
            ["files"] = new JsonArray(
                new JsonObject { ["path"] = root + "\\Blue Harbor\\scene.mp4", ["size"] = SampleSize }),
        };
        var (port, handler) = Over(listing.ToJsonString(), [root]);

        var folder = await port.AddressAsync(Target(handler), CoveRoot + "/Blue Harbor", TestCt);
        var agreed = await port.AgreedRootAsync(Target(handler), CoveRoot, TestCt);

        Assert.Equal(root + "\\Blue Harbor", folder.InstancePath);
        Assert.Equal(root, agreed.InstancePath);
        Assert.Contains(
            handler.Targets,
            sent => sent.Contains(
                WebUtility.UrlEncode(root + "\\Blue Harbor\\"), StringComparison.OrdinalIgnoreCase));
    }

    // A library keeps files directly in its root as readily as in folders under it. Such a folder is
    // the root, and it has to resolve to that root rather than to none: a blank one reports the run
    // as holding folders under no library path, and leaves the registration with no root to pick.
    [Fact]
    public async Task TheLibraryRootItselfIsAddressedAndNamesItsOwnRoot()
    {
        var (port, handler) = Over(HoldingTheSample, ["/data"]);

        var addressed = await port.AddressAsync(Target(handler), CoveRoot, TestCt);

        Assert.Equal(CoveRoot, addressed.CoveRoot);
    }

    [Fact]
    public async Task ACandidateTheInstanceReportsADirectoryAtDoesNotResolve()
    {
        var (port, handler) = Over(HoldingADirectory, ["/data"]);

        var addressed = await port.AddressAsync(Target(handler), CoveRoot + "/Blue Harbor", TestCt);

        Assert.Null(addressed.InstancePath);
        Assert.Equal(FolderAgreementRefusal.NothingResolved, addressed.Refusal);
        Assert.Equal(["/data/Blue Harbor/scene.mp4", Sample], addressed.Tried);
    }

    [Fact]
    public async Task ACandidateOfAnotherLengthDoesNotResolve()
    {
        var (port, handler) = Over(HoldingAnotherLength, ["/data"]);

        var addressed = await port.AddressAsync(Target(handler), CoveRoot + "/Blue Harbor", TestCt);

        Assert.Equal(FolderAgreementRefusal.NothingResolved, addressed.Refusal);
    }

    // Two probes, one per candidate: the rebuild under the instance's declared root, and the
    // library's own spelling. What a run costs grows with the roots an operator configured, never
    // with the folders under them.
    [Fact]
    public async Task ManyFoldersUnderOneRootCostOneSampleFileAndOneRoundOfProbes()
    {
        var samples = new CountingSampleFiles(new SampleFile(Sample, SampleSize));
        var declared = InstanceRoots.Declaring("/data");
        var (port, handler) = Over(HoldingTheSample, declared, samples);
        var target = Target(handler);

        foreach (var folder in new[] { "Blue Harbor", "Tushy", "Vixen", "Blacked" })
        {
            var addressed = await port.AddressAsync(target, CoveRoot + "/" + folder, TestCt);
            Assert.Equal("/data/" + folder, addressed.InstancePath);
        }

        Assert.Equal(1, samples.Reads);
        Assert.Equal(1, declared.Reads());
        Assert.Equal(
            2, handler.Targets.Count(sent => sent.Contains("filesystem", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ARootHoldingNoFileAsksTheInstanceNothing()
    {
        var samples = new CountingSampleFiles(null);
        var (port, handler) = Over(HoldingTheSample, ["/data"], samples);

        var addressed = await port.AddressAsync(Target(handler), CoveRoot + "/Blue Harbor", TestCt);

        Assert.Equal(FolderAgreementRefusal.NoFileToProbeWith, addressed.Refusal);
        Assert.DoesNotContain(
            handler.Targets, sent => sent.Contains("filesystem", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFolderUnderNoLibraryRootIsAddressedByNothing()
    {
        var (port, handler) = Over(HoldingTheSample, ["/data"]);

        var addressed = await port.AddressAsync(Target(handler), "H:/Elsewhere/Blue Harbor", TestCt);

        Assert.Equal(FolderAgreementRefusal.FolderUnderNoLibraryRoot, addressed.Refusal);
        Assert.Empty(handler.Requests);
    }

    // A probe that could not be read is not the same as nothing having resolved.
    [Fact]
    public async Task AnAnswerOfAnotherShapeIsAProbeThatCouldNotBeRead()
    {
        var (port, handler) = Over("[]", ["/data"]);

        var addressed = await port.AddressAsync(Target(handler), CoveRoot + "/Blue Harbor", TestCt);

        Assert.Equal(FolderAgreementRefusal.ProbeCouldNotBeRead, addressed.Refusal);
    }

    [Fact]
    public async Task AnInstanceDeclaringNoRootAnswersItsOwnReason()
    {
        var (port, handler) = Over(HoldingTheSample, declaredRoots: []);

        var addressed = await port.AddressAsync(Target(handler), CoveRoot + "/Blue Harbor", TestCt);

        Assert.Equal(FolderAgreementRefusal.InstanceDeclaresNoRoot, addressed.Refusal);
    }

    // An unread list says nothing about how many root folders the instance has.
    [Fact]
    public async Task ARootFolderListThatCouldNotBeReadIsNotAnInstanceDeclaringNoRoot()
    {
        var unread = new RecordingWhisparrClient().Answering(
            nameof(IWhisparrClient.ReadRootFoldersAsync), RecordingWhisparrClient.Json(500, string.Empty));
        var (port, handler) = Over(HoldingTheSample, unread);

        var addressed = await port.AddressAsync(Target(handler), CoveRoot + "/Blue Harbor", TestCt);

        Assert.Equal(FolderAgreementRefusal.ProbeCouldNotBeRead, addressed.Refusal);
        Assert.Empty(addressed.Tried);
        Assert.Empty(handler.Requests);
    }

    // The tail is taken below the root, so the shallower root produces a tail carrying the segment
    // the instance's own root already holds, and the rebuilt candidate then names a path neither
    // system has.
    [Fact]
    public async Task AFolderUnderTwoNestedLibraryRootsIsAddressedUnderTheMoreSpecificOne()
    {
        const string nestedSample = "/shared/media/Blue Harbor/scene.mp4";
        var listing = """
            {"parent":"/data/media/Blue Harbor/","directories":[],
             "files":[{"path":"/data/media/Blue Harbor/scene.mp4","size":41,"type":"file"}]}
            """;
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, listing);
        var port = new FolderAddressPort(
            new CountingSampleFiles(new SampleFile(nestedSample, SampleSize)),
            new RecordingLibrary(reached: true, ["/shared", "/shared/media"]),
            InstanceRoots.Of("/data/media"),
            new OptionsStore(new FakeStore(), NullLogger.Instance),
            new FolderAgreementCache(TimeProvider.System),
            NullLogger<FolderAddressPort>.Instance);

        var addressed = await port.AddressAsync(
            Target(handler), "/shared/media/Blue Harbor", TestCt);

        Assert.Null(addressed.Refusal);
        Assert.Equal("/data/media/Blue Harbor", addressed.InstancePath);
        Assert.Equal("/shared/media", addressed.CoveRoot);
    }

    private static FolderAddressTarget Target(BodyRecordingHandler handler)
        => new(
            new WhisparrBinding(Address, Key),
            TestWhisparrClient.Over(handler));

    private static (FolderAddressPort Port, BodyRecordingHandler Handler) Over(
        string listing,
        string[] declaredRoots,
        ISampleFilePort? samples = null)
        => Over(listing, InstanceRoots.Declaring(declaredRoots), samples);

    private static (FolderAddressPort Port, BodyRecordingHandler Handler) Over(
        string listing,
        RecordingWhisparrClient declared,
        ISampleFilePort? samples = null)
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, listing);

        return (
            new FolderAddressPort(
                samples ?? new CountingSampleFiles(new SampleFile(Sample, SampleSize)),
                new RecordingLibrary(reached: true, [CoveRoot]),
                InstanceRoots.ReadFrom(declared),
                new OptionsStore(new FakeStore(), NullLogger.Instance),
                new FolderAgreementCache(TimeProvider.System),
                NullLogger<FolderAddressPort>.Instance),
            handler);
    }
}
