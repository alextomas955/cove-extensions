using System.Text.Json.Nodes;
using Cove.Core.Entities;
using Cove.Plugins;
using Microsoft.Extensions.Logging.Abstractions;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Options;

public sealed class OptionsMigrationInitializeTests
{
    private const string DramaRoot = "/drama";

    private const string LegacyBlob = """
        {"FilenameTemplate":"$title","ExcludeTags":["spoiler"],"TagDestinations":{"drama":"/drama"}}
        """;

    private static async Task<Renamer> LoadAsync(
        LibraryDatabase library, FakeStore store, params string[] libraryPaths)
    {
        var ext = RenamerFixture.Create();
        ((IStatefulExtension)ext).SetStore(store);
        await ext.InitializeAsync(library.HostServices(libraryPaths).BuildShipped(ext));
        return ext;
    }

    // The journal tables alone, so every read of a library table throws.
    private static async Task LoadWithoutLibraryTablesAsync(JournalOnlyDatabase db, FakeStore store)
    {
        var ext = RenamerFixture.Create();
        ((IStatefulExtension)ext).SetStore(store);
        await ext.InitializeAsync(db.HostServices().BuildShipped(ext));
    }

    private static async Task SeedTagsAsync(LibraryDatabase library, params (int Id, string Name)[] tags)
    {
        await using var db = library.NewContext();
        foreach (var (id, name) in tags)
        {
            db.Add(new Tag { Id = id, Name = name });
        }

        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task NoTagRows_DefersWithoutWriting_AndALaterLoadOnceTheTableIsReadableConverts()
    {
        // Every name resolves to nothing in an empty table, and a conversion would delete the user's rules.
        await using var library = await LibraryDatabase.CreateAsync();
        var store = new FakeStore();
        await store.SetAsync(OptionsStore.Key, LegacyBlob);

        await LoadAsync(library, store, DramaRoot);
        Assert.Equal(LegacyBlob, await store.GetAsync(OptionsStore.Key));
        Assert.Null(await store.GetAsync(OptionsMigration.SchemaKey));

        await SeedTagsAsync(library, (13, "spoiler"), (14, "drama"));
        await LoadAsync(library, store, DramaRoot);

        Assert.Equal(OptionsMigration.CurrentSchema, await store.GetAsync(OptionsMigration.SchemaKey));
        var options = await new OptionsStore(store, NullLogger.Instance).LoadAsync();
        Assert.Equal([13], options.ExcludeTagIds);
        Assert.Equal(DramaRoot, options.TagDestinations[14].Root);
    }

    [Fact]
    public async Task NoStoredOptions_WritesNothing()
    {
        await using var library = await LibraryDatabase.CreateAsync();
        var store = new FakeStore();

        await LoadAsync(library, store, DramaRoot);

        Assert.Empty(await store.GetAllAsync());
    }

    [Fact]
    public async Task IdKeyedRulesWithBarePathDestinations_ConvertOnlyTheDestinations_AndStamp()
    {
        const string idKeyed = """
            {"FilenameTemplate":"$title","ExcludeTagIds":[13],"TagDestinations":{"14":"/drama"}}
            """;
        await using var library = await LibraryDatabase.CreateAsync();
        var store = new FakeStore();
        await store.SetAsync(OptionsStore.Key, idKeyed);

        await LoadAsync(library, store, DramaRoot);

        Assert.Equal(OptionsMigration.CurrentSchema, await store.GetAsync(OptionsMigration.SchemaKey));
        var stored = JsonNode.Parse((await store.GetAsync(OptionsStore.Key))!)!;
        Assert.Equal(DramaRoot, (string?)stored["TagDestinations"]!["14"]!["Root"]);
        Assert.Equal("", (string?)stored["TagDestinations"]!["14"]!["Template"]);
        Assert.Equal([13], (await new OptionsStore(store, NullLogger.Instance).LoadAsync()).ExcludeTagIds);
    }

    [Fact]
    public async Task AGalleryEntry_InAStampedBlob_IsRemovedSoTheOtherSettingsStillLoad()
    {
        await using var library = await LibraryDatabase.CreateAsync();
        var store = new FakeStore();
        await store.SetAsync(OptionsStore.Key,
            """{"FilenameTemplate":"$studio","Kinds":{"gallery":{"Enabled":false},"Text":{"Enabled":false}}}""");
        await store.SetAsync(OptionsMigration.SchemaKey, "4");

        await LoadAsync(library, store);

        var options = await new OptionsStore(store, NullLogger.Instance).LoadAsync();
        Assert.Equal("$studio", options.FilenameTemplate);
        Assert.Equal([RenamerFileKind.Text], options.Kinds.Keys);
        Assert.False(options.IsKindEnabled(RenamerFileKind.Text));
    }

    [Fact]
    public async Task AnUnresolvableRule_IsDroppedWhileTheRestSurvives()
    {
        await using var library = await LibraryDatabase.CreateAsync();
        await SeedTagsAsync(library, (14, "drama"));
        var store = new FakeStore();
        await store.SetAsync(OptionsStore.Key, LegacyBlob);

        await LoadAsync(library, store, DramaRoot);

        var options = await new OptionsStore(store, NullLogger.Instance).LoadAsync();
        Assert.Empty(options.ExcludeTagIds);
        Assert.Equal(DramaRoot, options.TagDestinations[14].Root);
    }

    [Fact]
    public async Task WhenTheLibraryReadThrows_WritesNothingAndDoesNotStamp()
    {
        var store = new FakeStore();
        await store.SetAsync(OptionsStore.Key, LegacyBlob);
        int setsBefore = store.SetCallCount;

        await using var db = await JournalOnlyDatabase.CreateAsync();
        await LoadWithoutLibraryTablesAsync(db, store);

        Assert.Equal(setsBefore, store.SetCallCount);
        Assert.Equal(LegacyBlob, await store.GetAsync(OptionsStore.Key));
        Assert.Null(await store.GetAsync(OptionsMigration.SchemaKey));
    }

    [Fact]
    public async Task OnceStamped_TheStoredBlobIsNotEvenRead()
    {
        // Without the stamp every load would read and parse the settings again.
        var store = new FakeStore();
        await store.SetAsync(OptionsStore.Key, LegacyBlob);
        await store.SetAsync(OptionsMigration.SchemaKey, OptionsMigration.CurrentSchema);
        store.GetKeys.Clear();

        // No library tables, so a read of one would throw.
        await using var db = await JournalOnlyDatabase.CreateAsync();
        await LoadWithoutLibraryTablesAsync(db, store);

        Assert.DoesNotContain(OptionsStore.Key, store.GetKeys);
    }

    [Fact]
    public async Task AnAlreadyIdKeyedStore_IsStampedWithoutAnyLibraryRead()
    {
        // These keys are ids already and must not be read as names.
        var store = new FakeStore();
        await new OptionsStore(store, NullLogger.Instance).SaveAsync(
            new RenamerOptions
            {
                TagDestinations = { [14] = Dest.At(DramaRoot, "$studio") },
                ExcludeTagIds = { 13 },
            });
        string? saved = await store.GetAsync(OptionsStore.Key);
        int setsBefore = store.SetCallCount;

        // No library tables, so the stamp shows that none was read.
        await using var db = await JournalOnlyDatabase.CreateAsync();
        await LoadWithoutLibraryTablesAsync(db, store);

        Assert.Equal(OptionsMigration.CurrentSchema, await store.GetAsync(OptionsMigration.SchemaKey));
        Assert.Equal(saved, await store.GetAsync(OptionsStore.Key));

        Assert.Equal(setsBefore + 1, store.SetCallCount);

        var options = await new OptionsStore(store, NullLogger.Instance).LoadAsync();
        Assert.Equal(
            new Dictionary<int, Destination> { [14] = Dest.At(DramaRoot, "$studio") },
            options.TagDestinations);
        Assert.Equal([13], options.ExcludeTagIds);
    }

    [Fact]
    public async Task WhenTheStampWriteFails_TheRewriteAndItsDroppedNamesAreStillOnTheRecord()
    {
        // The log line is the only record of a dropped name, so it must come before the writes, which can fail.
        var store = new FakeStore();
        await store.SetAsync(
            OptionsStore.Key, """{"ExcludeTags":["spoiler","tag-that-no-longer-exists"]}""");
        store.Writing = key => key == OptionsMigration.SchemaKey
            ? throw new InvalidOperationException("the stamp write failed")
            : Task.CompletedTask;

        await using var library = await LibraryDatabase.CreateAsync();
        await SeedTagsAsync(library, (13, "spoiler"));
        var log = new CapturingLogger<Renamer>();
        library.Log = log;

        await LoadAsync(library, store, DramaRoot);

        Assert.Equal([13], (await new OptionsStore(store, NullLogger.Instance).LoadAsync()).ExcludeTagIds);
        Assert.Contains(log.Entries, e => e.EventId == RuleDroppedEvent);

        Assert.Contains(log.Entries, e => e.EventId == MigrationFailedEvent);
        Assert.Null(await store.GetAsync(OptionsMigration.SchemaKey));
    }

    [Fact]
    public async Task AStoreStampedAtThePreviousSchema_StillHasItsDroppedSortConverted()
    {
        // Written out. Read from CurrentSchema it could not show that the number was not raised.
        const string previousSchema = "3";
        const string blob = """{"FilenameTemplate":"$title","Performers":{"Sort":"FavoriteFirst"}}""";
        var store = new FakeStore();
        await store.SetAsync(OptionsStore.Key, blob);
        await store.SetAsync(OptionsMigration.SchemaKey, previousSchema);

        await using var library = await LibraryDatabase.CreateAsync();
        await LoadAsync(library, store, DramaRoot);

        Assert.Equal(OptionsMigration.CurrentSchema, await store.GetAsync(OptionsMigration.SchemaKey));
        Assert.Equal(
            "NameAsc", (string?)JsonNode.Parse((await store.GetAsync(OptionsStore.Key))!)!["Performers"]!["Sort"]);
        Assert.Equal("$title", (await new OptionsStore(store, NullLogger.Instance).LoadAsync()).FilenameTemplate);
    }

    private const int RuleDroppedEvent = 1068;

    private const int MigrationFailedEvent = 1066;
}
