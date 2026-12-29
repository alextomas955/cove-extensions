using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cove.Extensions.Shared.Tests;

public sealed class ExtensionOptionsStoreTests
{
    private static readonly JsonSerializerOptions Json = new();

    private static ExtensionOptionsStore<ToyOptions> Store(
        FakeStore fake,
        ILogger? logger = null,
        Func<ToyOptions, ToyOptions>? normalize = null)
        => new(fake, Json, logger ?? NullLogger.Instance, normalize);

    private static string Canonical(ToyOptions options) => JsonSerializer.Serialize(options, Json);

    private static async Task<FakeStore> Holding(string blob)
    {
        var fake = new FakeStore();
        await fake.SetAsync(ExtensionOptionsStore<ToyOptions>.Key, blob);
        return fake;
    }

    [Fact]
    public async Task LoadAsync_AbsentKey_ReturnsTheDefaults()
    {
        var loaded = await Store(new FakeStore()).LoadAsync();

        Assert.Equal(Canonical(new ToyOptions()), Canonical(loaded));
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

    // A number has no null, so such a value is as unreadable as a text there.
    [Theory]
    [InlineData("this is not json {{{")]
    [InlineData("""{"Name":"stored","Count":null}""")]
    public async Task LoadAsync_UnreadableBlob_ReturnsTheDefaults_AndLogsOneWarning(string blob)
    {
        var log = new CapturingLogger<ToyOptions>();

        var loaded = await Store(await Holding(blob), log).LoadAsync();

        Assert.Equal(Canonical(new ToyOptions()), Canonical(loaded));

        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.IsType<JsonException>(entry.Error, exactMatch: false);
    }

    [Fact]
    public async Task LoadAsync_NonNullableMembersStoredAsNull_TakeTheirDefaults_AndTheRestStaysAsStored()
    {
        var fake = await Holding("""{"Name":null,"Items":null,"Nested":null,"Count":5}""");

        var loaded = await Store(fake).LoadAsync();

        Assert.Equal("default-name", loaded.Name);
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
        => new(fake, Json, NullLogger.Instance);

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

    [Fact]
    public async Task LoadAsync_ANullInsideAnEntry_CostsThatMemberOfThatEntry()
    {
        var store = CollectionsStore(await HoldingCollections(HoldingNullsInsideEntries));

        AssertOnlyTheNullsAreGone(await store.LoadAsync());
    }

    // Bound as a request body is, with the options that let every null through.
    [Fact]
    public async Task Repair_GivesWhatALoadOfTheSameValueGives()
    {
        var bound = JsonSerializer.Deserialize<ToyCollections>(HoldingNullsInsideEntries, Json)!;
        Assert.Null(bound.Rules[0].Label);
        var store = CollectionsStore(await HoldingCollections(HoldingNullsInsideEntries));

        var repaired = store.Repair(bound);

        AssertOnlyTheNullsAreGone(repaired);
        Assert.Equal(JsonSerializer.Serialize(await store.LoadAsync(), Json), JsonSerializer.Serialize(repaired, Json));
    }

    private const string HoldingNullsInsideEntries = """
        {
          "Rules": [{ "Label": null, "Ids": [1] }, { "Label": "second", "Ids": null }],
          "OptionalRules": [null, { "Label": null, "Ids": [2] }],
          "Map": { "a": { "Label": null, "Ids": [3] }, "gone": null },
          "Bounded": [null, "one"],
          "Optional": { "Label": null, "Ids": [4] }
        }
        """;

    private static void AssertOnlyTheNullsAreGone(ToyCollections loaded)
    {
        Assert.Equivalent(
            new ToyCollections
            {
                Rules = [new() { Ids = [1] }, new() { Label = "second" }],
                OptionalRules = [null, new() { Ids = [2] }],
                Map = { ["a"] = new() { Ids = [3] } },
                Bounded = ["one"],
                Optional = new() { Ids = [4] },
            },
            loaded,
            strict: true);
        Assert.Equal("nested-label", loaded.Rules[0].Label);
    }

    [Theory]
    [InlineData("null", new string[0])]
    [InlineData("""[null,"one","two","three"]""", new[] { "one", "two" })]
    public async Task LoadAsync_ASetterThatReadsItsValue_NeverSeesTheNull(string stored, string[] expected)
    {
        var store = CollectionsStore(await HoldingCollections($$"""{"Name":"kept","Bounded":{{stored}}}"""));

        var loaded = await store.LoadAsync();

        Assert.Equal("kept", loaded.Name);
        Assert.Equal(expected, loaded.Bounded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheGivenSerializerOptions_DecideTheSpelling_AndStillReadANullAsNull(bool alreadyUsed)
    {
        var given = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() },
        };
        if (alreadyUsed)
        {
            JsonSerializer.Serialize(new ToyCollections(), given);
        }

        var fake = await HoldingCollections("""{"name":null,"day":"Friday","unknown":1}""");
        var store = new ExtensionOptionsStore<ToyCollections>(fake, given, NullLogger.Instance);

        var loaded = await store.LoadAsync();
        Assert.Equal(("default-name", DayOfWeek.Friday), (loaded.Name, loaded.Day));
        Assert.Equal(alreadyUsed, given.IsReadOnly);

        await store.SaveAsync(loaded);
        Assert.Contains("\"day\":\"Friday\"", await fake.GetAsync(ExtensionOptionsStore<ToyCollections>.Key));
        Assert.Null(JsonSerializer.Deserialize<ToyCollections>("""{"name":null}""", given)!.Name);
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
