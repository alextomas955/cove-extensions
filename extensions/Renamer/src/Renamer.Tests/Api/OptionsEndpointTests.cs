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

        // The stored value, because its spelling is what every existing install already holds.
        var stored = JsonNode.Parse((await store.GetAsync(OptionsStore.Key))!)!;
        Assert.Equal("$title", (string?)stored["FilenameTemplate"]);
        Assert.Equal("DropAll", (string?)stored["Performers"]!["OnOverflow"]);

        var view = await host.Client.GetFromJsonAsync<OptionsView>(Route, Web);
        Assert.NotNull(view);
        Assert.Equal("$title", view.Options.FilenameTemplate);
        Assert.Equal(OverflowPolicy.DropAll, view.Options.Performers.OnOverflow);
    }

    // The committed document, because the TypeScript types are generated from it. RenamerOptions would agree
    // with its own serialization.
    [Fact]
    public async Task Get_WritesEveryMemberTheWireDocumentDeclares()
    {
        await using var host = await TransportHost.BootAsync(Configurer());

        var options = JsonNode.Parse(await host.Client.GetStringAsync(Route))!["options"]!.AsObject();

        using var document = JsonDocument.Parse(
            await File.ReadAllTextAsync(
                ExtensionOpenApiDocumentTests.CommittedDocumentPath(ShippedExtension.Manifest.Id)));
        var declared = document.RootElement
            .GetProperty("components").GetProperty("schemas").GetProperty(nameof(RenamerOptions))
            .GetProperty("properties")
            .EnumerateObject()
            .Select(property => property.Name)
            .Order(StringComparer.Ordinal);

        Assert.Equal(declared, options.Select(entry => entry.Key).Order(StringComparer.Ordinal));
    }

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

    [Fact]
    public async Task Put_ARuleWithANullInIt_StoresTheMembersInitialValue_AndKeepsTheRestOfTheRule()
    {
        var store = await StoreHolding(null);
        await using var host = await TransportHost.BootAsync(Configurer(), store);

        var put = await host.Client.PutAsync(
            Route, JsonBody("""{"fieldReplacers":[{"targetToken":"title","find":null,"replace":"x"}],"kinds":{"video":null}}"""));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var stored = JsonNode.Parse((await store.GetAsync(OptionsStore.Key))!)!;
        Assert.Equal(
            """[{"TargetToken":"title","Find":"","Replace":"x"}]""", stored["FieldReplacers"]!.ToJsonString());
        Assert.Equal("""{"Video":null}""", stored["Kinds"]!.ToJsonString());
        Assert.Equal(await host.Client.GetStringAsync(Route), await put.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Put_OverAnUnreadableBlob_StoresTheRepairedOptions_AndAnswersWithThem()
    {
        var store = await StoreHolding("{not json");
        await using var host = await TransportHost.BootAsync(Configurer(), store);

        var put = await host.Client.PutAsync(
            Route, JsonBody("""{"FilenameTemplate":"$title","FilenameMax":0,"FullPathMax":0,"DropOrder":null,"CrossVolumeConcurrency":0,"SameVolumeConcurrency":-1}"""));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var stored = JsonNode.Parse((await store.GetAsync(OptionsStore.Key))!)!;
        Assert.Equal("$title", (string?)stored["FilenameTemplate"]);
        Assert.Equal(255, (int?)stored["FilenameMax"]);
        Assert.Equal(259, (int?)stored["FullPathMax"]);
        Assert.Equal(1, (int?)stored["CrossVolumeConcurrency"]);
        Assert.Equal(8, (int?)stored["SameVolumeConcurrency"]);
        Assert.Equal(
            ["videoCodec", "audioCodec", "frameRate", "resolution", "tags", "studioCode", "studio", "performers", "date"],
            stored["DropOrder"]!.AsArray().Select(field => (string?)field));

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

        // The panel reads the code to decide what it says.
        var problem = await put.Content.ReadFromJsonAsync<JsonElement>(Web);
        Assert.Equal("INVALID_OPTIONS", problem.GetProperty(Problems.CodeMember).GetString());
        Assert.Equal(0, store.SetCallCount);
    }

    // The null restore does not reach inside a collection, so a null entry survives the load.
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
