using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Addressing;

// How long a reading of a stated path is good for. These cases need two Whisparrs at addresses of their
// own, and the test host has one.
public sealed class FolderAgreementMappingTests
{
    private const string CoveRoot = "G:/Downloads/P";

    private const string Sample = "G:/Downloads/P/Blue Harbor/scene.mp4";

    private const long SampleSize = 41;

    private const string Key = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";

    // The size matches SampleSize. A different one stops the candidate resolving.
    private const string HoldingTheSample = """
        {"parent":"/mnt/media/","directories":[],
         "files":[{"path":"/mnt/media/Blue Harbor/scene.mp4","name":"scene.mp4","size":41,"type":"file"}]}
        """;

    private const string HoldingNothing = """
        {"parent":"/mnt/media/","directories":[],"files":[]}
        """;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // A different connection address points this extension at a filesystem the previous instance's
    // reading says nothing about. Two Whisparrs behind one reverse proxy differ by their base path
    // alone, so a reading kept for the authority would answer the second with the first one's
    // filesystem spelling.
    [Theory]
    [InlineData("http://whisparr:6969", "http://other-whisparr:6969")]
    [InlineData("http://proxy:443/whisparr-a", "http://proxy:443/whisparr-b")]
    public async Task AReadingIsNotReusedOnceTheStoredInstanceAddressIsAnotherOne(
        string firstAddress, string secondAddress)
    {
        var options = await StoringAsync("/mnt/media");
        var cache = new FolderAgreementCache(TimeProvider.System);
        var declared = InstanceRoots.Declaring("/data");
        var first = BodyRecordingHandler.Answering(HttpStatusCode.OK, HoldingTheSample);
        var mapped = await Port(options, declared, cache).AddressAsync(
            Target(first, new Uri(firstAddress)),
            CoveRoot + "/Blue Harbor",
            TestCt);
        Assert.Equal("/mnt/media/Blue Harbor", mapped.InstancePath);

        var second = BodyRecordingHandler.Answering(HttpStatusCode.OK, HoldingNothing);

        var addressed = await Port(options, declared, cache).AddressAsync(
            Target(second, new Uri(secondAddress)),
            CoveRoot + "/Blue Harbor",
            TestCt);

        Assert.Null(addressed.InstancePath);
        Assert.Equal(FolderAgreementRefusal.NothingResolved, addressed.Refusal);
        Assert.Equal(1, Probes(second));
    }

    [Fact]
    public async Task AnAddressStoredWithATrailingSeparatorMeetsTheEntryEstablishedWithoutOne()
    {
        var options = await StoringAsync("/mnt/media");
        var cache = new FolderAgreementCache(TimeProvider.System);
        var declared = InstanceRoots.Declaring("/data");
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, HoldingTheSample);
        await Port(options, declared, cache).AddressAsync(
            Target(handler, new Uri("http://proxy:443/whisparr-a")),
            CoveRoot + "/Blue Harbor",
            TestCt);

        var addressed = await Port(options, declared, cache).AddressAsync(
            Target(handler, new Uri("http://proxy:443/whisparr-a/")),
            CoveRoot + "/Tushy",
            TestCt);

        Assert.Equal("/mnt/media/Tushy", addressed.InstancePath);
        Assert.Equal(1, Probes(handler));
    }

    private static FolderAddressTarget Target(BodyRecordingHandler handler, Uri address)
        => new(
            new WhisparrBinding(address, Key),
            TestWhisparrClient.Over(handler));

    private static FolderAddressPort Port(
        OptionsStore options, RecordingWhisparrClient declared, FolderAgreementCache cache)
        => new FolderAddressPort(
            new CountingSampleFiles(new SampleFile(Sample, SampleSize)),
            new RecordingLibrary(reached: true, [CoveRoot]),
            InstanceRoots.ReadFrom(declared),
            options,
            cache,
            NullLogger<FolderAddressPort>.Instance);

    private static async Task<OptionsStore> StoringAsync(string mapping)
    {
        var options = new OptionsStore(new FakeStore(), NullLogger.Instance);
        await options.SaveAsync(Mapping(mapping), TestCt);
        return options;
    }

    private static WhisparrSyncOptions Mapping(string mapping)
        => new()
        {
            InstanceSettings = new()
            {
                OutboundMappings = [new OutboundRootMapping { CoveRoot = CoveRoot, InstanceRoot = mapping }],
            },
        };

    private static int Probes(BodyRecordingHandler handler)
        => handler.Targets.Count(sent => sent.Contains("filesystem", StringComparison.Ordinal));
}
