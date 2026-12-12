using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Library;

// The expiry is driven by a clock the test moves rather than by a sleep, so the boundary itself is
// the subject.
public sealed class SyncPreviewCacheTests
{
    private static readonly DateTimeOffset Start =
        new(2026, 9, 10, 12, 0, 0, TimeSpan.Zero);

    private const string Instance = "http://whisparr:6969/";

    [Fact]
    public void ACountJustTakenIsAnsweredWithItsThreeNumbers()
    {
        var clock = new MovableClock(Start);
        var cache = new SyncPreviewCache(clock);

        cache.Hold(Instance, Counted(5898, 4, 1648));

        var held = cache.Held(Instance);
        Assert.NotNull(held);
        Assert.Equal(5898, held.NotYetThere);
        Assert.Equal(4, held.AlreadyThere);
        Assert.Equal(1648, held.Skipped);
    }

    [Fact]
    public void ACountInsideItsLifetimeIsStillAnswered()
    {
        var clock = new MovableClock(Start);
        var cache = new SyncPreviewCache(clock);
        cache.Hold(Instance, Counted(1, 2, 3));

        clock.Advance(SyncPreviewCache.Lifetime - TimeSpan.FromSeconds(1));

        Assert.NotNull(cache.Held(Instance));
    }

    // Nothing, rather than the figures with a stale flag beside them. A caller handed both would
    // have to decide what to do with a stale count.
    [Fact]
    public void ACountPastItsLifetimeIsAnsweredByNothing()
    {
        var clock = new MovableClock(Start);
        var cache = new SyncPreviewCache(clock);
        cache.Hold(Instance, Counted(1, 2, 3));

        clock.Advance(SyncPreviewCache.Lifetime);

        Assert.Null(cache.Held(Instance));
    }

    // A count taken against one instance is a wrong answer for another, not an approximate one.
    [Fact]
    public void ACountIsAnsweredOnlyForTheInstanceItWasTakenAgainst()
    {
        var cache = new SyncPreviewCache(new MovableClock(Start));

        cache.Hold(Instance, Counted(1, 2, 3));

        Assert.NotNull(cache.Held(Instance));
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

        cache.Hold(Instance, Counted(1, 2, 3));

        Assert.False(cache.RecountFailed(Instance));
        Assert.NotNull(cache.Held(Instance));
    }

    private static SyncPreviewView Counted(int notYetThere, int alreadyThere, int skipped)
        => new(notYetThere, alreadyThere, skipped, 0, Start, MetadataSource.StashDb, IdentityEndpoint.StashDb);
}
