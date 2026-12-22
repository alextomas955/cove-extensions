using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Missing;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Missing;

// What the entry holds is one instance's own row ids. A caller that took them from this cache goes
// on to address a write by them, so an entry answered for another instance would send one
// installation's row number to a different installation.
public sealed class InstanceCatalogueCacheTests
{
    private const string Key = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";

    private static readonly WhisparrEntityCatalogue Listed = WhisparrEntityCatalogue.Listing(
        [new("a-scene", "A scene", null, null, null, null, [], [], false, false, InstanceSceneId: 57)]);

    [Fact]
    public void AnotherInstanceIsAnsweredNothing()
    {
        var cache = new InstanceCatalogueCache(TimeProvider.System);
        cache.Hold(At("http://whisparr-a.invalid:6969"), MetadataSource.StashDb, WhisparrEntityKind.Studio, "a-studio", Listed);

        Assert.Null(
            cache.Held(At("http://whisparr-b.invalid:6969"), MetadataSource.StashDb, WhisparrEntityKind.Studio, "a-studio"));
    }

    // An instance switched to the other metadata source names its scenes in another namespace, so
    // what it held before the switch is not an answer for it now.
    [Fact]
    public void TheSameInstanceReadingAnotherSourceIsAnsweredNothing()
    {
        var cache = new InstanceCatalogueCache(TimeProvider.System);
        cache.Hold(At("http://whisparr.invalid:6969"), MetadataSource.StashDb, WhisparrEntityKind.Studio, "a-studio", Listed);

        Assert.Null(
            cache.Held(At("http://whisparr.invalid:6969"), MetadataSource.ThePornDb, WhisparrEntityKind.Studio, "a-studio"));
    }

    // Two instances behind one reverse proxy differ by their URL base alone, which a stored address
    // keeps.
    [Fact]
    public void AnotherInstanceUnderTheSameAuthorityIsAnsweredNothing()
    {
        var cache = new InstanceCatalogueCache(TimeProvider.System);
        cache.Hold(At("http://whisparr.invalid/one"), MetadataSource.StashDb, WhisparrEntityKind.Studio, "a-studio", Listed);

        Assert.Null(cache.Held(At("http://whisparr.invalid/two"), MetadataSource.StashDb, WhisparrEntityKind.Studio, "a-studio"));
    }

    // A key rotated against the same address still names the instance whose rows these are, so the
    // entry stands. The key is not part of what identifies an instance.
    [Fact]
    public void TheSameInstanceUnderANewKeyIsAnsweredWhatItHeld()
    {
        var cache = new InstanceCatalogueCache(TimeProvider.System);
        cache.Hold(At("http://whisparr.invalid:6969"), MetadataSource.StashDb, WhisparrEntityKind.Studio, "a-studio", Listed);

        Assert.Equal(
            Listed,
            cache.Held(
                At("http://whisparr.invalid:6969", "ffffffffffffffffffffffffffffffff"),
                MetadataSource.StashDb,
                WhisparrEntityKind.Studio,
                "a-studio"));
    }

    private static WhisparrBinding At(
        string address, string apiKey = Key)
        => new(new Uri(address), apiKey);
}
