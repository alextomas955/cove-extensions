using System.Net;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Whisparr;

// How often Whisparr is asked which metadata source it takes its scenes from. Each case changes the
// source between two reads, so a held answer and a new one differ.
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

        Assert.Equal("StashDB", (await ReadAsync(host)).ProviderName);
        host.Whisparr.MetadataSource["sceneMetadataSource"] = "tpdb";
        Assert.Equal(second, (await ReadAsync(host)).ProviderName);

        Assert.Equal(asked, host.Whisparr.Requests.Count(sent => sent.Is(HttpMethod.Get, "config/metadatasource")));
    }

    [Fact]
    public async Task ALockedSourceIsHeldForItsOwnAddressOnly()
    {
        await using var host = await StartAsync(locked: true);
        await ReadAsync(host);
        host.Whisparr.MetadataSource["sceneMetadataSource"] = "tpdb";
        host.Whisparr.Answering = sent => sent.Address.ToString() == Elsewhere + "/api/v5/config/metadatasource"
            ? WhisparrDouble.Json(HttpStatusCode.OK, host.Whisparr.MetadataSource.ToJsonString())
            : null;

        await host.MoveConnectionAsync(Elsewhere);

        Assert.Equal("ThePornDB", (await ReadAsync(host)).ProviderName);
    }

    private static async Task<WhisparrSyncHost> StartAsync(bool locked)
    {
        var host = await WhisparrSyncHost.StartAsync();
        host.Whisparr.MetadataSource["locked"] = locked;
        await host.Library.StudioAsync(ExampleLibrary.Studio);
        return host;
    }

    private static Task<MissingPageView> ReadAsync(WhisparrSyncHost host)
        => host.GetAsync<MissingPageView>("entity/studio/1/missing");
}
