using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests;

public sealed class ExpiringStoreTests
{
    private readonly MovableClock _clock = new(new DateTimeOffset(2026, 9, 10, 12, 0, 0, TimeSpan.Zero));

    // A held null is an answer too: the reading was taken and found nothing.
    [Theory]
    [InlineData("a value")]
    [InlineData(null)]
    public void AValueIsHeldUntilItsOwnTimeIsOver(string? value)
    {
        var store = new ExpiringStore<string, string?>(_clock);
        store.Set("short", value, TimeSpan.FromMinutes(2));
        store.Set("long", value, TimeSpan.FromMinutes(30));

        _clock.Advance(TimeSpan.FromSeconds(119));
        Assert.True(store.TryGet("short", out var held));
        Assert.Equal(value, held);

        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.False(store.TryGet("short", out _));
        Assert.True(store.TryGet("long", out _));
    }

    // A reader who tries one address after another would otherwise leave a value behind for each.
    [Fact]
    public void StoringAValueDropsTheOnesWhoseTimeIsOver()
    {
        var store = new ExpiringStore<string, int>(_clock);
        store.Set("over", 1, TimeSpan.FromMinutes(2));
        store.Set("held", 2, TimeSpan.FromMinutes(30));
        _clock.Advance(TimeSpan.FromMinutes(2));

        store.Set("new", 3, TimeSpan.FromMinutes(2));

        var left = new List<string>();
        store.RemoveWhere((key, _) =>
        {
            left.Add(key);
            return false;
        });
        Assert.Equal(["held", "new"], left.Order());
    }

    [Fact]
    public void OnlyTheValuesThatMatchAreRemoved()
    {
        var store = new ExpiringStore<string, int>(_clock);
        store.Set("one", 1, TimeSpan.FromMinutes(2));
        store.Set("two", 2, TimeSpan.FromMinutes(2));

        store.RemoveWhere((key, value) => key == "one" && value == 1);

        Assert.False(store.TryGet("one", out _));
        Assert.True(store.TryGet("two", out _));
    }
}
