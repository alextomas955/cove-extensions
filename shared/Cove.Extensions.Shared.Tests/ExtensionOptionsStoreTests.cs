using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cove.Extensions.Shared.Tests;

public sealed class ExtensionOptionsStoreTests
{
    private static readonly JsonSerializerOptions Json = new();

    // Differs from the model's own initial values, so a result shows where it came from.
    private static ToyOptions FromFactory() => new() { Name = "from-factory" };

    private static ExtensionOptionsStore<ToyOptions> Store(
        FakeStore fake,
        ILogger? logger = null,
        Func<ToyOptions, ToyOptions>? normalize = null)
        => new(fake, Json, FromFactory, logger ?? NullLogger.Instance, normalize);

    private static string Canonical(ToyOptions options) => JsonSerializer.Serialize(options, Json);

    private static async Task<FakeStore> Holding(string blob)
    {
        var fake = new FakeStore();
        await fake.SetAsync(ExtensionOptionsStore<ToyOptions>.Key, blob);
        return fake;
    }

    [Fact]
    public async Task LoadAsync_AbsentKey_ReturnsTheFactoryValue()
    {
        var loaded = await Store(new FakeStore()).LoadAsync();

        Assert.Equal(Canonical(FromFactory()), Canonical(loaded));
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RoundTripsEveryMember()
    {
        var fake = new FakeStore();
        var store = Store(fake);
        var custom = new ToyOptions
        {
            Name = "custom",
            Items = ["only"],
            Nested = new ToyNested { Label = "custom-label", Ids = [1, 2] },
            Note = null,
            Count = 9,
        };

        await store.SaveAsync(custom);
        var loaded = await store.LoadAsync();

        Assert.Equal(Canonical(custom), Canonical(loaded));
    }

    [Fact]
    public async Task SaveAsync_PersistsOneBlob_UnderTheOptionsKey()
    {
        var fake = new FakeStore();

        await Store(fake).SaveAsync(new ToyOptions { Name = "saved" });

        var all = await fake.GetAllAsync();
        var blob = Assert.Single(all);
        Assert.Equal("options", blob.Key);
        Assert.Equal("saved", JsonSerializer.Deserialize<ToyOptions>(blob.Value, Json)!.Name);
    }

    [Fact]
    public async Task LoadAsync_CorruptBlob_ReturnsTheFactoryValue_AndLogsOneWarning()
    {
        var log = new CapturingLogger<ToyOptions>();

        var loaded = await Store(await Holding("this is not json {{{"), log).LoadAsync();

        Assert.Equal(Canonical(FromFactory()), Canonical(loaded));

        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.IsType<JsonException>(entry.Error, exactMatch: false);
    }

    [Fact]
    public async Task LoadAsync_NonNullableMembersStoredAsNull_TakeTheFactoryDefault_AndTheRestStaysAsStored()
    {
        var fake = await Holding("""{"Name":null,"Items":null,"Nested":null,"Count":5}""");

        var loaded = await Store(fake).LoadAsync();

        Assert.Equal("from-factory", loaded.Name);
        Assert.Equal(["first", "second"], loaded.Items);
        Assert.Equal(JsonSerializer.Serialize(new ToyNested(), Json), JsonSerializer.Serialize(loaded.Nested, Json));
        Assert.Equal(5, loaded.Count);
    }

    [Fact]
    public async Task LoadAsync_NestedMemberStoredAsNull_TakesItsDefault_AndItsSiblingStaysAsStored()
    {
        var fake = await Holding("""{"Nested":{"Label":"stored-label","Ids":null}}""");

        var loaded = await Store(fake).LoadAsync();

        Assert.Equal([7], loaded.Nested.Ids);
        Assert.Equal("stored-label", loaded.Nested.Label);
    }

    [Fact]
    public async Task LoadAsync_NullableMemberStoredAsNull_StaysNull()
    {
        var fake = await Holding("""{"Note":null}""");

        var loaded = await Store(fake).LoadAsync();

        Assert.Null(loaded.Note);
    }

    [Fact]
    public async Task LoadAsync_Normalize_SeesTheRestoredMembers()
    {
        // Throws on a null list, so it must run after the restore.
        var fake = await Holding("""{"Items":null}""");

        var loaded = await Store(fake, normalize: o => o with { Count = o.Items.Count }).LoadAsync();

        Assert.Equal(2, loaded.Count);
    }

    private static ExtensionOptionsStore<ToyCollections> CollectionsStore(FakeStore fake)
        => new(fake, Json, () => new ToyCollections(), NullLogger.Instance);

    private static async Task<FakeStore> HoldingCollections(string blob)
    {
        var fake = new FakeStore();
        await fake.SetAsync(ExtensionOptionsStore<ToyCollections>.Key, blob);
        return fake;
    }

    [Fact]
    public async Task LoadAsync_ANullInsideACollectionTheModelDeclaresNonNull_IsDropped()
    {
        var store = CollectionsStore(await HoldingCollections(
            """{"Name":"kept","Rules":[null,{"Label":"real"}],"Map":{"gone":null,"kept":{"Label":"m"}}}"""));

        var loaded = await store.LoadAsync();

        Assert.Equal("kept", loaded.Name);
        Assert.Equal(["real"], loaded.Rules.Select(rule => rule.Label));
        Assert.Equal(["kept"], loaded.Map.Keys);
    }

    [Fact]
    public async Task LoadAsync_ANullInsideACollectionTheModelAllows_IsKept()
    {
        var store = CollectionsStore(await HoldingCollections("""{"OptionalRules":[null]}"""));

        var loaded = await store.LoadAsync();

        Assert.Single(loaded.OptionalRules);
        Assert.Null(loaded.OptionalRules[0]);
    }

    // RespectNullableAnnotations would refuse the whole value here, and every setting would be lost.
    [Fact]
    public async Task LoadAsync_OneUnusableMember_CostsThatMemberAndNotTheRest()
    {
        var store = Store(await Holding("""{"Name":"user-chose-this","Items":null,"Count":99}"""));

        var loaded = await store.LoadAsync();

        Assert.Equal("user-chose-this", loaded.Name);
        Assert.Equal(99, loaded.Count);
        Assert.Equal(new ToyOptions().Items, loaded.Items);
    }
}
