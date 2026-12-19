using System.Net;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Whisparr;

// Asserted over the captured request rather than over a constant. The generated client composes
// the route and escapes the query, so the only source for what leaves is a request it made.
public sealed class InstanceFolderReadTests
{
    // The shape the instance answers a directory listing with.
    private const string Listing = """
        {"parent":"/data/","directories":[],"files":[{"path":"/data/a.mp4","size":41}]}
        """;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AskingForADirectoryCarriesItAndAsksForFiles()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, Listing);
        var client = TestWhisparrClient.Over(handler);

        await client.ReadInstanceFolderAsync("/data/Blue Harbor/", TestCt);

        Assert.Equal("/api/v5/filesystem", Assert.Single(handler.Requests).Path);
        var target = Assert.Single(handler.Targets);
        Assert.Contains("path=%2fdata%2fBlue+Harbor%2f", target, StringComparison.Ordinal);
        Assert.Contains("includeFiles=true", target, StringComparison.Ordinal);
    }

    // Without the trailing separator the instance treats the spelling as a partial name and
    // describes the parent instead.
    [Fact]
    public async Task ADirectoryWithNoTrailingSeparatorIsStillSentAsThatDirectory()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, Listing);
        var client = TestWhisparrClient.Over(handler);

        await client.ReadInstanceFolderAsync("/data/Blue Harbor", TestCt);

        Assert.Contains(
            "path=%2fdata%2fBlue+Harbor%2f", Assert.Single(handler.Targets), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABlankDirectoryIsRefusedWithoutAsking()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, Listing);
        var client = TestWhisparrClient.Over(handler);

        await Assert.ThrowsAsync<ArgumentException>(
            () => client.ReadInstanceFolderAsync("  ", TestCt));

        Assert.Empty(handler.Requests);
    }
}
