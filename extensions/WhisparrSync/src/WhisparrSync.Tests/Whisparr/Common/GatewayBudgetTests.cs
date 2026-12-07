using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Tests.Whisparr;

// The budgets here are milliseconds so a case finishes. What is under test is that the number the
// target names is the one the request is bounded by, not the size of either shipped number.
public sealed class GatewayBudgetTests
{
    private const string SomeKey = "0123456789abcdef0123456789abcdef";
    private const string SomeStudioIdentifier = "a30bc641-6afe-4c80-9c73-ecb68104a68d";

    private static readonly Uri SomeAddress = new("http://whisparr:6969");
    private static readonly TimeSpan LongerThanTheSlowAnswer = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ShorterThanTheSlowAnswer = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan TheSlowAnswer = TimeSpan.FromMilliseconds(400);

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // Over a gateway built the way ConfigureServices builds one, so what bounds the send is the
    // target's budget and nothing a case supplied.
    [Fact]
    public async Task AnAnswerSlowerThanTheTargetsBudgetIsGivenUpOn()
    {
        using var gateway = new WhisparrGateway(() => new SlowHandler(TheSlowAnswer));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ReadAsync(gateway, ShorterThanTheSlowAnswer));
    }

    [Fact]
    public async Task TheSameAnswerIsWaitedForWhereTheTargetAsksForLonger()
    {
        using var gateway = new WhisparrGateway(() => new SlowHandler(TheSlowAnswer));

        Assert.Equal(HttpStatusCode.OK, await ReadAsync(gateway, LongerThanTheSlowAnswer));
    }

    [Fact]
    public void AReadOfEverythingHeldIsBudgetedAboveAPerItemCall()
        => Assert.True(WhisparrTransport.LibraryReadTimeout > WhisparrTransport.RequestTimeout);

    // Driving the real timeout would mean waiting out the per-item budget, so the case records the
    // budget each registration was built with, which is the value the request is bounded by. The
    // instance parses every entry in the folder before it answers.
    [Fact]
    public async Task ListingAFoldersImportableFilesIsBudgetedForAReadOfEverythingInIt()
    {
        var builtWith = new List<TimeSpan>();
        var client = RecordingBudgets(builtWith);

        await client.ListImportableFilesAsync("/data/Tushy", TestCt);

        Assert.Contains(WhisparrTransport.LibraryReadTimeout, builtWith);
        Assert.DoesNotContain(WhisparrTransport.RequestTimeout, builtWith);
    }

    // Budgeted for a read of everything held it would wait minutes on an instance that had already
    // stopped answering.
    [Fact]
    public async Task ReadingOneStudioIsBudgetedAsAPerItemCall()
    {
        var builtWith = new List<TimeSpan>();
        var client = RecordingBudgets(builtWith);

        await client.ReadStudioAsync(SomeStudioIdentifier, TestCt);

        Assert.Contains(WhisparrTransport.RequestTimeout, builtWith);
        Assert.DoesNotContain(WhisparrTransport.LibraryReadTimeout, builtWith);
    }

    private static IWhisparrClient RecordingBudgets(List<TimeSpan> builtWith)
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, "[]");
        var http = new HttpClient(handler);
        WhisparrTransport.Configure(http);
        var gateway = new WhisparrGateway(() => handler, c => builtWith.Add(c.Timeout));
        return new WhisparrInstanceFactory(
                new WhisparrTransport(http, gateway, NullLogger.Instance),
                gateway,
                NullLogger.Instance)
            .Bound(new WhisparrBinding(SomeAddress, SomeKey));
    }

    private static async Task<HttpStatusCode> ReadAsync(WhisparrGateway gateway, TimeSpan budget)
    {
        using var apis = gateway.For(new WhisparrTarget(SomeAddress, SomeKey, budget));
        return (await apis.Api<WhisparrApi.IRootFolderApi>().GetRootfolderAsync(TestCt)).StatusCode;
    }

    private sealed class SlowHandler(TimeSpan delay) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json"),
            };
        }
    }
}
