using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Tests.Whisparr;

// The budgets here are milliseconds so a case finishes. What is under test is that the number the
// target names is the one the request is bounded by, not the size of either shipped number.
public sealed class TargetBudgetTests
{
    private const string SomeKey = "0123456789abcdef0123456789abcdef";
    private const string SomeStudioIdentifier = "a30bc641-6afe-4c80-9c73-ecb68104a68d";

    private static readonly Uri SomeAddress = new("http://whisparr:6969");

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // Over a registry built the way ConfigureServices builds one, so what bounds the send is the
    // target's budget and nothing a case supplied. The message names the timeout that ran out, which
    // tells the target's own number from the default of HttpClient.
    [Theory]
    [InlineData(50)]
    [InlineData(100)]
    public async Task AnAnswerThatDoesNotComeIsGivenUpOnAtTheTargetsOwnBudget(int milliseconds)
    {
        var budget = TimeSpan.FromMilliseconds(milliseconds);
        using var registry = new GeneratedClientRegistry(
            target => WhisparrTransport.Register(target, () => new SilentHandler()));
        using var apis = registry.Reach(new WhisparrTarget(SomeAddress, SomeKey, budget));

        var stopped = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => apis.Api<WhisparrApi.IRootFolderApi>().GetRootfolderAsync(TestCt));

        Assert.Contains($" {budget.TotalSeconds} ", stopped.Message, StringComparison.Ordinal);
    }

    // Driving the real timeout would mean waiting out the per-item budget. A registration is held
    // per budget, so a target naming the budget the call was sent under reuses the call's
    // registration and asks for no handler of its own. Budgeted for a read of everything held it
    // would wait minutes on an instance that had already stopped answering.
    [Fact]
    public async Task ReadingOneStudioIsBudgetedAsAPerItemCall()
    {
        using var budgets = new BudgetProbe();

        await budgets.Client.ReadEntityAsync(WhisparrEntityKind.Studio, SomeStudioIdentifier, TestCt);

        Assert.False(budgets.AsksForAHandler<WhisparrApi.IStudioApi>(WhisparrTransport.RequestTimeout));
        Assert.True(budgets.AsksForAHandler<WhisparrApi.IStudioApi>(WhisparrTransport.LibraryReadTimeout));
    }

    private sealed class BudgetProbe : IDisposable
    {
        private readonly GeneratedClientRegistry _registry;
        private int _handlersAskedFor;

        public BudgetProbe()
        {
            var whisparr = new WhisparrDouble();
            _registry = new(target => WhisparrTransport.Register(target, () =>
            {
                _handlersAskedFor++;
                return whisparr;
            }));
            Client = new WhisparrInstance(
                new WhisparrBinding(SomeAddress, SomeKey),
                new WhisparrTransport(new HttpClient(whisparr), _registry, NullLogger<WhisparrTransport>.Instance),
                NullLogger.Instance);
        }

        public WhisparrInstance Client { get; }

        // The api the call itself used, because each api is its own client with its own handler.
        public bool AsksForAHandler<TApi>(TimeSpan budget)
            where TApi : notnull
        {
            var before = _handlersAskedFor;
            using var apis = _registry.Reach(new WhisparrTarget(SomeAddress, SomeKey, budget));
            _ = apis.Api<TApi>();
            return _handlersAskedFor > before;
        }

        public void Dispose() => _registry.Dispose();
    }

    private sealed class SilentHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException("This wait has no end.");
        }
    }
}
