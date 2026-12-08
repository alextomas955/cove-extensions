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

    // Driving the real timeout would mean waiting out the per-item budget. A registration is held
    // per budget, so a target naming the budget the call was sent under reuses the call's
    // registration and asks for no handler of its own. The instance parses every entry in the
    // folder before it answers.
    [Fact]
    public async Task ListingAFoldersImportableFilesIsBudgetedForAReadOfEverythingInIt()
    {
        using var budgets = new BudgetProbe();

        await budgets.Client.ListImportableFilesAsync("/data/Tushy", TestCt);

        Assert.False(
            budgets.AsksForAHandler<WhisparrApi.IManualImportApi>(WhisparrTransport.LibraryReadTimeout));
        Assert.True(
            budgets.AsksForAHandler<WhisparrApi.IManualImportApi>(WhisparrTransport.RequestTimeout));
    }

    // Budgeted for a read of everything held it would wait minutes on an instance that had already
    // stopped answering.
    [Fact]
    public async Task ReadingOneStudioIsBudgetedAsAPerItemCall()
    {
        using var budgets = new BudgetProbe();

        await budgets.Client.ReadStudioAsync(SomeStudioIdentifier, TestCt);

        Assert.False(budgets.AsksForAHandler<WhisparrApi.IStudioApi>(WhisparrTransport.RequestTimeout));
        Assert.True(budgets.AsksForAHandler<WhisparrApi.IStudioApi>(WhisparrTransport.LibraryReadTimeout));
    }

    private static async Task<HttpStatusCode> ReadAsync(WhisparrGateway gateway, TimeSpan budget)
    {
        using var apis = gateway.For(new WhisparrTarget(SomeAddress, SomeKey, budget));
        return (await apis.Api<WhisparrApi.IRootFolderApi>().GetRootfolderAsync(TestCt)).StatusCode;
    }

    private sealed class BudgetProbe : IDisposable
    {
        private readonly WhisparrGateway _gateway;
        private int _handlersAskedFor;

        public BudgetProbe()
        {
            var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, "[]");
            var http = new HttpClient(handler);
            WhisparrTransport.Configure(http);
            _gateway = new WhisparrGateway(() =>
            {
                _handlersAskedFor++;
                return handler;
            });
            Client = new WhisparrInstanceFactory(
                    new WhisparrTransport(http, _gateway, NullLogger.Instance),
                    _gateway,
                    NullLogger.Instance)
                .Bound(new WhisparrBinding(SomeAddress, SomeKey));
        }

        public IWhisparrClient Client { get; }

        // The api the call itself used, because each api is its own client with its own handler.
        public bool AsksForAHandler<TApi>(TimeSpan budget)
            where TApi : notnull
        {
            var before = _handlersAskedFor;
            using var apis = _gateway.For(new WhisparrTarget(SomeAddress, SomeKey, budget));
            _ = apis.Api<TApi>();
            return _handlersAskedFor > before;
        }

        public void Dispose() => _gateway.Dispose();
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
