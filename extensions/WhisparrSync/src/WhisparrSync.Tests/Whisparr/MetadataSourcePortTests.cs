using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Identity;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

// The second answer always names the other source, so a read answered from what was held and a read
// sent again give different sources.
public sealed class MetadataSourcePortTests
{
    private static readonly WhisparrBinding Instance = new(new Uri("http://whisparr:6969/"), "a-key");

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ALockedAnswerIsHeldAndNotAskedForAgain()
    {
        var client = Answering(
            """{"sceneMetadataSource":"stashDb","locked":true}""",
            """{"sceneMetadataSource":"tpdb","locked":true}""");
        var port = new MetadataSourcePort(NullLogger<MetadataSourcePort>.Instance);

        var first = await port.ReadAsync(TestWhisparrClient.SourceOf(client), Instance, TestCt);
        var second = await port.ReadAsync(TestWhisparrClient.SourceOf(client), Instance, TestCt);

        Assert.Equal(MetadataSource.StashDb, first.Source);
        Assert.Equal(MetadataSource.StashDb, second.Source);
        Assert.Equal([nameof(IWhisparrClient.ReadMetadataSourceAsync)], client.Verbs);
    }

    // The instance accepts a change to an unlocked source, so the next request reads it again.
    [Fact]
    public async Task AnUnlockedAnswerIsAskedForAgainOnTheNextRead()
    {
        var client = Answering(
            """{"sceneMetadataSource":"stashDb","locked":false}""",
            """{"sceneMetadataSource":"tpdb","locked":false}""");
        var port = new MetadataSourcePort(NullLogger<MetadataSourcePort>.Instance);

        var first = await port.ReadAsync(TestWhisparrClient.SourceOf(client), Instance, TestCt);
        var second = await port.ReadAsync(TestWhisparrClient.SourceOf(client), Instance, TestCt);

        Assert.Equal(MetadataSource.StashDb, first.Source);
        Assert.Equal(MetadataSource.ThePornDb, second.Source);
        Assert.Equal(2, client.Verbs.Count);
    }

    [Fact]
    public async Task ALockedAnswerIsHeldForItsOwnAddressOnly()
    {
        var client = Answering(
            """{"sceneMetadataSource":"stashDb","locked":true}""",
            """{"sceneMetadataSource":"tpdb","locked":true}""");
        var port = new MetadataSourcePort(NullLogger<MetadataSourcePort>.Instance);

        await port.ReadAsync(TestWhisparrClient.SourceOf(client), Instance, TestCt);
        var elsewhere = await port.ReadAsync(
            TestWhisparrClient.SourceOf(client),
            new WhisparrBinding(new Uri("http://another-whisparr:6969/"), "a-key"),
            TestCt);

        Assert.Equal(MetadataSource.ThePornDb, elsewhere.Source);
    }

    private static RecordingWhisparrClient Answering(string first, string second)
        => new RecordingWhisparrClient().Answering(
            nameof(IWhisparrClient.ReadMetadataSourceAsync),
            RecordingWhisparrClient.Json(200, first),
            RecordingWhisparrClient.Json(200, second));
}
