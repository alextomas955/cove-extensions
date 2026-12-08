using System.Net;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Tests.Whisparr;

// Each case asserts what a caller can observe: how many handlers the registration asked the factory
// for, and whether a provider from a discarded registration still answers. A case reading the cache
// itself would pass on a gateway that held one registration and used none of it.
public sealed class GatewayRegistrationTests
{
    private const string SomeKey = "0123456789abcdef0123456789abcdef";
    private const string OtherKey = "fedcba9876543210fedcba9876543210";

    private static readonly Uri SomeAddress = new("http://whisparr:6969");

    [Fact]
    public async Task APairReachedTwiceAsksForNoSecondHandler()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, "{}");
        var askedFor = 0;
        using var gateway = new WhisparrGateway(() =>
        {
            askedFor++;
            return handler;
        });

        await ReadThroughAsync(gateway, SomeAddress, SomeKey);
        var afterFirst = askedFor;
        await ReadThroughAsync(gateway, SomeAddress, SomeKey);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(afterFirst, askedFor);
    }

    // The address and key together are the cache key, so a request after a key change cannot travel
    // through a registration bound to the replaced credential.
    [Fact]
    public async Task AKeyChangedAgainstTheSameAddressAsksForAnotherHandler()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, "{}");
        var askedFor = 0;
        using var gateway = new WhisparrGateway(() =>
        {
            askedFor++;
            return handler;
        });

        await ReadThroughAsync(gateway, SomeAddress, SomeKey);
        var afterFirst = askedFor;
        await ReadThroughAsync(gateway, SomeAddress, OtherKey);

        Assert.True(askedFor > afterFirst, "a registration bound to the replaced key was reused");
    }

    // A discarded pair reached again is registered from nothing, so it asks the factory for another
    // handler. Counting handlers reads the cache the way a request does.
    [Fact]
    public async Task ANinthPairDiscardsTheLeastRecentlyReached()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, "{}");
        var askedFor = 0;
        using var gateway = new WhisparrGateway(() =>
        {
            askedFor++;
            return handler;
        });

        for (var pair = 1; pair <= 9; pair++)
        {
            await ReadThroughAsync(gateway, AddressNumbered(pair), SomeKey);
        }

        var afterNinePairs = askedFor;
        await ReadThroughAsync(gateway, AddressNumbered(1), SomeKey);

        Assert.True(askedFor > afterNinePairs, "the least recently reached pair was kept");
    }

    // The cap may not discard a registration a caller is still holding: that caller resolves its api
    // after the reach, and its request sends after that again.
    [Fact]
    public void ARegistrationAPairIsHoldingOutlivesTheCap()
    {
        using var gateway = new WhisparrGateway();

        using var held = gateway.For(new WhisparrTarget(AddressNumbered(1), SomeKey));
        for (var pair = 2; pair <= 9; pair++)
        {
            gateway.For(new WhisparrTarget(AddressNumbered(pair), SomeKey)).Dispose();
        }

        Assert.NotNull(held.Api<WhisparrApi.IHistoryApi>());
    }

    // Each pair is released first, as a finished request releases it. What the caller keeps is then a
    // spent handle, and that handle answering nothing is how disposal shows it discarded the provider
    // rather than leaking it.
    [Fact]
    public void DisposalDiscardsEveryRegistrationAndRefusesAFurtherReach()
    {
        var gateway = new WhisparrGateway();
        var first = gateway.For(new WhisparrTarget(AddressNumbered(1), SomeKey));
        var second = gateway.For(new WhisparrTarget(AddressNumbered(2), SomeKey));
        first.Dispose();
        second.Dispose();

        gateway.Dispose();

        Assert.Throws<ObjectDisposedException>(() => first.Api<WhisparrApi.IHistoryApi>());
        Assert.Throws<ObjectDisposedException>(() => second.Api<WhisparrApi.IHistoryApi>());
        Assert.Throws<ObjectDisposedException>(
            () => gateway.For(new WhisparrTarget(AddressNumbered(3), SomeKey)));
    }

    private static Uri AddressNumbered(int pair) => new($"http://whisparr{pair}:6969");

    private static async Task<WhisparrApi.IGetHistoryApiResponse> ReadThroughAsync(
        WhisparrGateway gateway, Uri address, string apiKey)
    {
        using var apis = gateway.For(new WhisparrTarget(address, apiKey));
        return await apis
            .Api<WhisparrApi.IHistoryApi>()
            .GetHistoryAsync(cancellationToken: TestContext.Current.CancellationToken);
    }
}
