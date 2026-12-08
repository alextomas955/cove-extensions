using System.Net;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Whisparr;

// The scope change replaces the studio with the resource its read answered, so what the read
// answered decides what the instance is sent.
public sealed class StudioScopeChangeTests
{
    private const int StudioId = 4;

    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    // The instance answers a refusal with a JSON object of its own. Composed from it, the replace
    // would carry the error's members as the studio.
    [Fact]
    public async Task AReadTheInstanceRefusedIsAnsweredAndNothingIsReplaced()
    {
        var sent = BodyRecordingHandler.AnsweringEach((method, _) => method == HttpMethod.Get
            ? (HttpStatusCode.NotFound, """{"message":"NotFound"}""")
            : (HttpStatusCode.Accepted, "{}"));

        var answered = await TestWhisparrClient.Over(sent)
            .SetStudioScopeAsync(StudioId, MonitorScope.AllScenes, TestCt);

        Assert.Equal((int)HttpStatusCode.NotFound, answered.StatusCode);
        Assert.Equal([HttpMethod.Get], sent.Requests.Select(request => request.Method));
    }

    // The control: a read that succeeded is replaced, so the case above is about the refusal.
    [Fact]
    public async Task AReadThatSucceededIsReplaced()
    {
        var sent = BodyRecordingHandler.AnsweringEach((method, _) => method == HttpMethod.Get
            ? (HttpStatusCode.OK, """{"id":4,"foreignId":"studio-4","monitored":true}""")
            : (HttpStatusCode.Accepted, "{}"));

        await TestWhisparrClient.Over(sent)
            .SetStudioScopeAsync(StudioId, MonitorScope.AllScenes, TestCt);

        Assert.Equal(
            [HttpMethod.Get, HttpMethod.Put], sent.Requests.Select(request => request.Method));
    }
}
