using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Import;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Import;

// The roots a held entry names are one instance's own hand-created paths. An entry answering for an
// instance it was not read from sends the next delivery's file to a root the new instance does not
// declare.
public sealed class ReportedRootCacheKeyTests : IDisposable
{
    private const string FirstAddress = "http://whisparr-first:6969";
    private const string SecondAddress = "http://whisparr-second:6969";
    private const string Key = "2a4a2a4a2a4a2a4a2a4a2a4a2a4a2a4a";

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    private readonly ExtensionTables _tables = new();

    public void Dispose() => _tables.Dispose();

    [Fact]
    public async Task ASecondReadAtADifferentAddressAnswersThatInstancesOwnRoots()
    {
        var instances = new RootsPerHost();
        _tables.Holding(FirstAddress, Key);
        var port = PortOver(instances);

        await port.ReadAsync(TestCt);
        await _tables.Credentials.ApplyAsync(
            CredentialWrite.Keep, SecondAddress, DateTimeOffset.UnixEpoch, TestCt);
        var second = await port.ReadAsync(TestCt);

        Assert.Equal(["/media/second"], second);
        Assert.Equal(
            ["whisparr-first", "whisparr-second"],
            instances.Bindings.Select(binding => binding.BaseAddress.Host));
    }

    // The control for the case above: a held entry still spares the instance a request, which is
    // what this cache exists for.
    [Fact]
    public async Task ASecondReadAtTheSameAddressIsAnsweredWithoutReachingTheInstance()
    {
        var instances = new RootsPerHost();
        _tables.Holding(FirstAddress, Key);
        var port = PortOver(instances);

        await port.ReadAsync(TestCt);
        var second = await port.ReadAsync(TestCt);

        Assert.Equal(["/media/first"], second);
        Assert.Single(instances.Bindings);
    }

    // The unconfigured reading is about nothing, so it must not answer for an address configured
    // afterwards.
    [Fact]
    public async Task ConfiguringAnAddressAfterAnUnconfiguredReadReachesTheInstance()
    {
        var instances = new RootsPerHost();
        var port = PortOver(instances);

        Assert.Null(await port.ReadAsync(TestCt));
        await _tables.Credentials.ApplyAsync(
            CredentialWrite.Replace(Key), FirstAddress, DateTimeOffset.UnixEpoch, TestCt);

        Assert.Equal(["/media/first"], await port.ReadAsync(TestCt));
    }

    // Held still, so what the two reads differ by is the address alone rather than an entry ageing
    // out between them.
    private ReportedRootPort PortOver(RootsPerHost instances)
        => new(
            instances.Bound,
            _tables.Credentials,
            new ReportedRootCache(new FixedClock(DateTimeOffset.UnixEpoch)),
            NullLogger<ReportedRootPort>.Instance);

    // Each instance declares a root naming itself, so an answer says which one produced it.
    private sealed class RootsPerHost
    {
        public List<WhisparrBinding> Bindings { get; } = [];

        public RecordingWhisparrClient Bound(WhisparrBinding binding)
        {
            Bindings.Add(binding);

            var root = binding.BaseAddress.Host == "whisparr-first"
                ? "/media/first"
                : "/media/second";

            return new RecordingWhisparrClient().Answering(
                nameof(IWhisparrClient.ReadRootFoldersAsync),
                RecordingWhisparrClient.Json(200, $$"""[{"path":"{{root}}"}]"""));
        }
    }
}
