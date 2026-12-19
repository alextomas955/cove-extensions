using System.Net;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Whisparr;

public sealed class SceneByRemoteIdReadingTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // stashId is the one key that narrows. The instance accepts stashIds and foreignId and ignores
    // both, answering with the whole catalogue.
    [Fact]
    public async Task TheComposedQueryCarriesExactlyOneNarrowingKey()
    {
        var handler = BodyRecordingHandler.Answering(HttpStatusCode.OK, "[]");
        using var http = new HttpClient(handler);
        var client = TestWhisparrClient.Over(http, handler);

        await client.ReadSceneByRemoteIdAsync("a-scene", TestCt);

        var target = handler.Targets[0];
        Assert.Equal(1, CountOf(target, "stashId="));
        Assert.DoesNotContain("stashIds=", target, StringComparison.Ordinal);
        Assert.DoesNotContain("foreignId=", target, StringComparison.Ordinal);
    }

    private static int CountOf(string text, string term)
    {
        var found = 0;
        var at = text.IndexOf(term, StringComparison.Ordinal);
        while (at >= 0)
        {
            found++;
            at = text.IndexOf(term, at + term.Length, StringComparison.Ordinal);
        }

        return found;
    }
}
