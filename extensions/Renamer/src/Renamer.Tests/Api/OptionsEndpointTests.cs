using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cove.Core.Auth;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.Logging.Abstractions;
using Renamer.Contracts;
using Renamer.Options;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Api;

public sealed class OptionsEndpointTests
{
    private const string Route = TransportHost.BaseRoute + "/options";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    // One settings document governs every kind, so these routes carry the permission Cove puts on its
    // own extension-data routes rather than a media permission. Holding write over one kind does not
    // reach it.
    private static FakePrincipalAccessor Configurer() =>
        FakePrincipalAccessor.WithPermissions(Permissions.ExtensionsConfigure);

    private static async Task<IExtensionStore> StoreHolding(string? optionsJson)
    {
        var store = new FakeStore();
        if (optionsJson is not null)
        {
            await store.SetAsync(OptionsStore.Key, optionsJson);
        }

        return store;
    }

    private static StringContent JsonBody(string json) => new(json, Encoding.UTF8, "application/json");

    [Fact]
    public async Task Get_WithNothingSaved_AnswersTheDefaultsAndNoPendingWork()
    {
        await using var host = await TransportHost.BootAsync(Configurer());

        var resp = await host.Client.GetAsync(Route);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        var view = await resp.Content.ReadFromJsonAsync<OptionsView>(Web);
        Assert.NotNull(view);
        Assert.Equal(OptionsJson.Canonical(new RenamerOptions()), OptionsJson.Canonical(view.Options));
        Assert.False(view.PendingNameMigration);
        Assert.False(view.PendingDestinationMigration);
        Assert.False(view.Unreadable);
    }

    [Fact]
    public async Task Put_StoresTheEditInThePersistedSpelling_AndGetReadsItBack()
    {
        var store = await StoreHolding(null);
        await using var host = await TransportHost.BootAsync(Configurer(), store);

        var loaded = JsonNode.Parse(await host.Client.GetStringAsync(Route))!["options"]!;
        loaded["filenameTemplate"] = "$title";

        var put = await host.Client.PutAsync(Route, JsonBody(loaded.ToJsonString()));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        // The stored blob, not the response: the spelling on disk is what every installed blob already
        // uses and what the extension's own load path reads.
        var stored = JsonNode.Parse((await store.GetAsync(OptionsStore.Key))!)!;
        Assert.Equal("$title", (string?)stored["FilenameTemplate"]);
        Assert.Equal("DropAll", (string?)stored["Performers"]!["OnOverflow"]);

        var view = await host.Client.GetFromJsonAsync<OptionsView>(Route, Web);
        Assert.NotNull(view);
        Assert.Equal("$title", view.Options.FilenameTemplate);
        Assert.Equal(OverflowPolicy.DropAll, view.Options.Performers.OnOverflow);
    }

    // The panel's type drops the generated optional markers, so every member has to be on the wire. A
    // member the server omitted would read as undefined behind a type that says it cannot be.
    //
    // Compared against the committed wire document, which is what the TypeScript types are generated
    // from, rather than against RenamerOptions itself: reading the expected names off the same type
    // the response is serialized from makes the two agree whatever either does, and a property the
    // model declares but never serializes is not a defect this test should report.
    [Fact]
    public async Task Get_WritesEveryMemberTheWireDocumentDeclares()
    {
        await using var host = await TransportHost.BootAsync(Configurer());

        var options = JsonNode.Parse(await host.Client.GetStringAsync(Route))!["options"]!.AsObject();

        using var document = JsonDocument.Parse(
            await File.ReadAllTextAsync(
                ExtensionOpenApiDocumentTests.CommittedDocumentPath(RenamerFixture.Manifest.Id)));
        var declared = document.RootElement
            .GetProperty("components").GetProperty("schemas").GetProperty(nameof(RenamerOptions))
            .GetProperty("properties")
            .EnumerateObject()
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal);

        Assert.Equal(declared, options.Select(entry => entry.Key).Order(StringComparer.Ordinal));
    }

    // The per-kind map is keyed by an enum, so its key crosses the same spelling boundary the property
    // names do, and the panel indexes that map by a key it has to spell correctly.
    [Fact]
    public async Task Get_SpellsThePerKindMapKeyForTheWire_AndPutStoresItBack()
    {
        var store = new FakeStore();
        await new OptionsStore(store, NullLogger.Instance).SaveAsync(new RenamerOptions
        {
            Kinds = new Dictionary<RenamerFileKind, KindOptions?> { [RenamerFileKind.Video] = new() { Enabled = false } },
        });
        await using var host = await TransportHost.BootAsync(Configurer(), store);

        var loaded = JsonNode.Parse(await host.Client.GetStringAsync(Route))!["options"]!;
        Assert.Equal(["video"], loaded["kinds"]!.AsObject().Select(entry => entry.Key));

        var put = await host.Client.PutAsync(Route, JsonBody(loaded.ToJsonString()));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var stored = JsonNode.Parse((await store.GetAsync(OptionsStore.Key))!)!;
        Assert.Equal(["Video"], stored["Kinds"]!.AsObject().Select(entry => entry.Key));
        Assert.False((bool?)stored["Kinds"]!["Video"]!["Enabled"]);
    }

    // A save stores what a load would answer, so no reader of the raw blob, and no build whose load
    // repairs less, sees a null list or a zero length cap.
    [Fact]
    public async Task Put_OverAnUnreadableBlob_StoresTheRepairedOptions_AndAnswersWithThem()
    {
        var store = await StoreHolding("{not json");
        await using var host = await TransportHost.BootAsync(Configurer(), store);

        var put = await host.Client.PutAsync(
            Route, JsonBody("""{"FilenameTemplate":"$title","FilenameMax":0,"FullPathMax":0,"DropOrder":null}"""));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var stored = JsonNode.Parse((await store.GetAsync(OptionsStore.Key))!)!;
        Assert.Equal("$title", (string?)stored["FilenameTemplate"]);
        Assert.Equal(255, (int?)stored["FilenameMax"]);
        Assert.Equal(259, (int?)stored["FullPathMax"]);
        Assert.Equal(
            ["videoCodec", "audioCodec", "frameRate", "resolution", "tags", "studioCode", "studio", "performers", "date"],
            stored["DropOrder"]!.AsArray().Select(field => (string?)field));

        // The panel shows this answer as what is stored, so it is the answer a later read gives.
        var answered = await put.Content.ReadAsStringAsync();
        Assert.Equal(255, (int?)JsonNode.Parse(answered)!["options"]!["filenameMax"]);
        Assert.Equal(await host.Client.GetStringAsync(Route), answered);
    }

    [Fact]
    public async Task Put_RefusesWhileNameKeyedRulesStillAwaitConversion()
    {
        const string legacy = """{"TagDestinations":{"anime":{"Root":"","Template":"x"}}}""";
        var store = await StoreHolding(legacy);
        await using var host = await TransportHost.BootAsync(Configurer(), store);

        var view = await host.Client.GetFromJsonAsync<OptionsView>(Route, Web);
        Assert.NotNull(view);
        Assert.True(view.PendingNameMigration);

        var put = await host.Client.PutAsync(Route, JsonBody("""{"FilenameTemplate":"$title"}"""));
        Assert.Equal(HttpStatusCode.Conflict, put.StatusCode);

        Assert.Equal(Problems.MediaType, put.Content.Headers.ContentType?.MediaType);
        var problem = await put.Content.ReadFromJsonAsync<JsonElement>(Web);
        Assert.Equal("MIGRATION_PENDING", problem.GetProperty(Problems.CodeMember).GetString());
        Assert.Equal(legacy, await store.GetAsync(OptionsStore.Key));
    }

    [Fact]
    public async Task Put_RefusesWhileADestinationIsStillABarePath()
    {
        const string legacy = """{"TagDestinations":{"7":"I:/library/anime"}}""";
        var store = await StoreHolding(legacy);
        await using var host = await TransportHost.BootAsync(Configurer(), store);

        var view = await host.Client.GetFromJsonAsync<OptionsView>(Route, Web);
        Assert.NotNull(view);
        Assert.True(view.PendingDestinationMigration);

        var put = await host.Client.PutAsync(Route, JsonBody("""{"FilenameTemplate":"$title"}"""));
        Assert.Equal(HttpStatusCode.Conflict, put.StatusCode);
        Assert.Equal(legacy, await store.GetAsync(OptionsStore.Key));
    }

    [Theory]
    [InlineData("{not json", true)]
    [InlineData("null", true)]
    [InlineData(" ", false)]
    public async Task Get_WithABlobThatHoldsNoOptions_AnswersDefaults_AndSaysWhenItWasUnreadable(
        string stored, bool unreadable)
    {
        await using var host = await TransportHost.BootAsync(Configurer(), await StoreHolding(stored));

        var view = await host.Client.GetFromJsonAsync<OptionsView>(Route, Web);
        Assert.NotNull(view);
        Assert.Equal(unreadable, view.Unreadable);
        Assert.Equal(OptionsJson.Canonical(new RenamerOptions()), OptionsJson.Canonical(view.Options));
    }

    [Fact]
    public async Task Put_WithABodyThatCannotBeParsed_IsRejectedAndWritesNothing()
    {
        var store = new FakeStore();
        await using var host = await TransportHost.BootAsync(Configurer(), store);

        var put = await host.Client.PutAsync(Route, JsonBody("{not json"));
        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);

        // The code as well as the status, because the panel reads the code to decide what it says. A
        // refusal that kept the status and lost the code would read here as the same answer.
        var problem = await put.Content.ReadFromJsonAsync<JsonElement>(Web);
        Assert.Equal("INVALID_OPTIONS", problem.GetProperty(Problems.CodeMember).GetString());
        Assert.Equal(0, store.SetCallCount);
    }

    // A caller who may rename videos may not reconfigure the extension: one settings document decides
    // how every kind is named and where it is moved, and the auto-rename it can switch on runs later as
    // System.
    [Fact]
    public async Task Put_WithMediaWriteButNotExtensionsConfigure_IsForbiddenAndWritesNothing()
    {
        var store = new FakeStore();
        await using var host = await TransportHost.BootAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead, Permissions.VideosWrite),
            store);

        var put = await host.Client.PutAsync(Route, JsonBody("""{"FilenameTemplate":"$title"}"""));

        Assert.Equal(HttpStatusCode.Forbidden, put.StatusCode);
        Assert.Equal(0, store.SetCallCount);
    }

    [Fact]
    public async Task Get_WithMediaReadButNotExtensionsConfigure_IsForbidden()
    {
        await using var host = await TransportHost.BootAsync(
            FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));

        var resp = await host.Client.GetAsync(Route);

        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
    }

    // A stored blob can carry a present key with no value: the store's non-null restore does not reach
    // inside a collection, so the entry survives the load and the serializer writes it out. The
    // generated client takes its nullability from the declaration, so the declaration has to admit it.
    [Fact]
    public async Task Get_AKindEntryWithNoValue_IsServedAsNull_AndTheContractSaysSo()
    {
        var store = await StoreHolding("""{"Kinds":{"Text":null}}""");
        await using var host = await TransportHost.BootAsync(Configurer(), store);

        var kinds = JsonNode.Parse(await host.Client.GetStringAsync(Route))!["options"]!["kinds"]!.AsObject();

        Assert.True(kinds.ContainsKey("text"));
        Assert.Null(kinds["text"]);
    }
}
