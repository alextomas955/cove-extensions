using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Connection;

// Every page a person opens asks on load. While the held setup reading says Whisparr is unreachable,
// each read answers the refusal its route gives an instance it could not reach, and sends nothing.
public sealed class WhisparrAccessHeldUnreachableTests
{
    [Theory]
    [InlineData("entity/studio/1/missing", "refusal", "whisparrCatalogueNotRead")]
    [InlineData("entity/studio/1/missing/count", "count", null)]
    [InlineData("scene/1", "refusal", "didNotReachWhisparr")]
    [InlineData("library/studio/status", "refusal", "instanceUnreachable")]
    public async Task AReadWhileTheHeldReadingSaysWhisparrIsUnreachableSendsNothing(
        string below, string member, string? expected)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.Unreachable = true;
        await host.GetAsync<SetupCheckView>("setup");
        host.Whisparr.Forget();

        var view = below.StartsWith("library/", StringComparison.Ordinal)
            ? await host.PostAsync<JsonObject>(below, new { coveIds = new[] { 1 } })
            : await host.GetAsync<JsonObject>(below);

        Assert.Equal(expected, view[member]?.GetValue<string>());
        Assert.Empty(host.Whisparr.Requests);
    }
}
