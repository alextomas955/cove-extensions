using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Library;

public sealed class SyncPreviewCacheTests
{
    private static readonly DateTimeOffset Start =
        new(2026, 9, 10, 12, 0, 0, TimeSpan.Zero);

    private const string Instance = "http://whisparr:6969/";

    private static readonly SyncPreviewView Counted =
        new(1, 2, 3, 0, Start, MetadataSource.StashDb, IdentityEndpoint.StashDb);

    // A count taken against one instance is a wrong answer for another, not an approximate one.
    [Fact]
    public void ACountIsAnsweredOnlyForTheInstanceItWasTakenAgainst()
    {
        var cache = new SyncPreviewCache(new MovableClock(Start));

        cache.Hold(Instance, Counted);

        Assert.Equal(Counted, cache.Held(Instance));
        Assert.Null(cache.Held("http://another-whisparr:6969/"));
    }

    // The page states the failure until a count replaces it, so a count that then finishes must
    // clear it.
    [Fact]
    public void ACountTakenAfterAFailedRecountReplacesTheFailure()
    {
        var cache = new SyncPreviewCache(new MovableClock(Start));
        cache.HoldRecountFailure(Instance);
        Assert.True(cache.RecountFailed(Instance));

        cache.Hold(Instance, Counted);

        Assert.False(cache.RecountFailed(Instance));
        Assert.Equal(Counted, cache.Held(Instance));
    }
}
