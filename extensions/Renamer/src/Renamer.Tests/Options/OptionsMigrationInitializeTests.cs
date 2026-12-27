using System.Text.Json.Nodes;
using Cove.Core.Entities;
using Cove.Plugins;
using Microsoft.Extensions.Logging.Abstractions;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Options;

public sealed class OptionsMigrationInitializeTests
{
    // The library path every stored destination in these blobs lives under.
    private const string DramaRoot = "/drama";

    private const string LegacyBlob = """
        {"FilenameTemplate":"$title","ExcludeTags":["spoiler"],"TagDestinations":{"drama":"/drama"}}
        """;

    private static async Task<Renamer> LoadAsync(
        LibraryDatabase library, FakeStore store, params string[] libraryPaths)
    {
        var ext = new Renamer();
        ((IStatefulExtension)ext).SetStore(store);
        await ext.InitializeAsync(library.BuildProvider(libraryPaths));
        return ext;
    }

    // Loads against a database holding the undo journal and nothing else, so the load itself
    // completes and every library read throws. A conversion that reached one is visible as the
    // seam's failure path.
    private static async Task LoadWithoutLibraryTablesAsync(JournalOnlyDatabase db, IExtensionStore store)
    {
        var ext = new Renamer();
        ((IStatefulExtension)ext).SetStore(store);
        await ext.InitializeAsync(db.BuildProvider());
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
        // Converting against an empty table resolves every name to nothing and writes the user's rules
        // away permanently, because the stamp would stop it ever being retried. The deferral has to be
        // a retry rather than a give-up, or the first load on an empty library would leave a
        // permanently unreadable configuration.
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
        // Rules already keyed by id need no entity read, but a destination still stored as a bare path
        // does not bind, so the destination half alone rewrites the blob.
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
        // The deferral above covers a read that succeeds and is empty. A read that throws is the other
        // way the table can be unavailable, and it arrives as an exception the load has to step over
        // rather than as a value the conversion can inspect.
        var store = new FakeStore();
        await store.SetAsync(OptionsStore.Key, LegacyBlob);
        int setsBefore = store.SetCallCount;

        // The undo journal and nothing else, so the load completes and the conversion's own read throws.
        await using var db = await JournalOnlyDatabase.CreateAsync();
        await LoadWithoutLibraryTablesAsync(db, store);

        Assert.Equal(setsBefore, store.SetCallCount);
        Assert.Equal(LegacyBlob, await store.GetAsync(OptionsStore.Key));
        Assert.Null(await store.GetAsync(OptionsMigration.SchemaKey));
    }

    [Fact]
    public async Task OnceStamped_TheStoredBlobIsNotEvenRead()
    {
        // What the stamp buys beyond the already-converted shape check: the stored blob, the whole of the
        // user's settings, is not read and re-parsed on every load.
        var store = new FakeStore();
        await store.SetAsync(OptionsStore.Key, LegacyBlob);
        await store.SetAsync(OptionsMigration.SchemaKey, OptionsMigration.CurrentSchema);
        store.GetKeys.Clear();

        // No library tables: a stamp that failed to short-circuit would read one and throw.
        await using var db = await JournalOnlyDatabase.CreateAsync();
        await LoadWithoutLibraryTablesAsync(db, store);

        Assert.DoesNotContain(OptionsStore.Key, store.GetKeys);
    }

    [Fact]
    public async Task AnAlreadyIdKeyedStore_IsStampedWithoutAnyLibraryRead()
    {
        // A fresh install already stores ids and destination objects. It must not pay for a library read,
        // and - the dangerous half - its int-spelled TagDestinations keys must never be re-read as names.
        var store = new FakeStore();
        await new OptionsStore(store, NullLogger.Instance).SaveAsync(
            new RenamerOptions
            {
                TagDestinations = { [14] = Dest.At(DramaRoot, "$studio") },
                ExcludeTagIds = { 13 },
            });
        string? saved = await store.GetAsync(OptionsStore.Key);
        int setsBefore = store.SetCallCount;

        // No library tables, so any read throws; the seam answers a throw by not stamping. A stamp is
        // therefore proof the conversion reached its end without touching a library table.
        await using var db = await JournalOnlyDatabase.CreateAsync();
        await LoadWithoutLibraryTablesAsync(db, store);

        Assert.Equal(OptionsMigration.CurrentSchema, await store.GetAsync(OptionsMigration.SchemaKey));
        Assert.Equal(saved, await store.GetAsync(OptionsStore.Key));

        // The stamp is the one write: the settings blob was left alone rather than rewritten identically.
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
        // A store write is a database write and can fail on its own. The conversion keeps no copy of the
        // originals, so the dropped-name line is the only trace of what it discarded: recording it after
        // both writes would throw that trace away on exactly the run that rewrote the settings.
        var store = new FakeStore();
        await store.SetAsync(
            OptionsStore.Key, """{"ExcludeTags":["spoiler","tag-that-no-longer-exists"]}""");
        var failing = new FailingStampStore(store);

        await using var library = await LibraryDatabase.CreateAsync();
        await SeedTagsAsync(library, (13, "spoiler"));
        var log = new CapturingLogger<Renamer>();
        library.Log = log;

        var ext = new Renamer();
        ((IStatefulExtension)ext).SetStore(failing);
        await ext.InitializeAsync(library.BuildProvider(DramaRoot));

        Assert.Equal([13], (await new OptionsStore(store, NullLogger.Instance).LoadAsync()).ExcludeTagIds);
        Assert.Contains(log.Entries, e => e.EventId == RuleDroppedEvent);

        // The store is left unstamped so a later load retries.
        Assert.Contains(log.Entries, e => e.EventId == MigrationFailedEvent);
        Assert.Null(await store.GetAsync(OptionsMigration.SchemaKey));
    }

    [Fact]
    public async Task AStoreStampedAtThePreviousSchema_StillHasItsDroppedSortConverted()
    {
        // The stamp short-circuits the whole conversion, so a blob converted under the earlier stamp
        // is never looked at again unless the stamp moves. The previous value is written as a literal:
        // a test re-reading CurrentSchema passes whatever that value becomes and cannot see a missing
        // bump.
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

    // The dropped-rule warning, the only trace of a rule the conversion discarded.
    private const int RuleDroppedEvent = 1068;

    // The load-time catch that reports a conversion which could not complete.
    private const int MigrationFailedEvent = 1066;

    private sealed class FailingStampStore(IExtensionStore inner) : IExtensionStore
    {
        public Task<string?> GetAsync(string key, CancellationToken ct = default) => inner.GetAsync(key, ct);

        public Task SetAsync(string key, string value, CancellationToken ct = default) =>
            key == OptionsMigration.SchemaKey
                ? throw new InvalidOperationException("the stamp write failed")
                : inner.SetAsync(key, value, ct);

        public Task DeleteAsync(string key, CancellationToken ct = default) => inner.DeleteAsync(key, ct);

        public Task<Dictionary<string, string>> GetAllAsync(CancellationToken ct = default) =>
            inner.GetAllAsync(ct);
    }
}
