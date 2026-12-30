using System.Net;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Connection;

// Each case changes the source between two reads, so a held answer and a new one differ.
public sealed class MetadataSourcePortTests
{
    private const string Elsewhere = "http://another-whisparr:6969";

    // Whisparr refuses to change a source it has locked.
    [Theory]
    [InlineData(true, "StashDB", 1)]
    [InlineData(false, "ThePornDB", 2)]
    public async Task ALockedSourceIsAskedForOnceAndAnyOtherOnEachRead(bool locked, string second, int asked)
    {
        await using var host = await StartAsync(locked);

        Assert.Equal("StashDB", (await host.MissingPageAsync()).ProviderName);
        host.Whisparr.MetadataSource["sceneMetadataSource"] = "tpdb";
        Assert.Equal(second, (await host.MissingPageAsync()).ProviderName);

        Assert.Equal(asked, host.Whisparr.Requests.Count(sent => sent.Is(HttpMethod.Get, "config/metadatasource")));
    }

    [Fact]
    public async Task ALockedSourceIsHeldForItsOwnAddressOnly()
    {
        await using var host = await StartAsync(locked: true);
        await host.MissingPageAsync();
        host.Whisparr.MetadataSource["sceneMetadataSource"] = "tpdb";
        host.Whisparr.Answering = sent => sent.Address.ToString() switch
        {
            Elsewhere + "/api/v5/config/metadatasource"
                => WhisparrDouble.Json(HttpStatusCode.OK, host.Whisparr.MetadataSource.ToJsonString()),
            Elsewhere + "/api/v5/system/status"
                => WhisparrDouble.Json(HttpStatusCode.OK, host.Whisparr.SystemStatus.ToJsonString()),
            _ => null,
        };

        await host.MoveConnectionAsync(Elsewhere);

        Assert.Equal("ThePornDB", (await host.MissingPageAsync()).ProviderName);
    }

    private static async Task<WhisparrSyncHost> StartAsync(bool locked)
    {
        var host = await WhisparrSyncHost.StartAsync();
        host.Whisparr.MetadataSource["locked"] = locked;
        await host.Library.StudioAsync(ExampleLibrary.Studio);
        return host;
    }
}
