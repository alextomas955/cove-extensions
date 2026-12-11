using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

// The instance a connection test reaches. The status read is composed by the generated client and
// sent through the transport, so what a case reads back is the request that left rather than a call
// log. A case may run a competing write while the request is in flight, as a delivery or a settings
// save committed in that window does.
internal sealed class StatusRecordingHandler : HttpMessageHandler
{
    private readonly HttpStatusCode? _status;
    private readonly string _body;
    private readonly Func<CancellationToken, Task>? _during;

    private StatusRecordingHandler(
        HttpStatusCode? status, string body, Func<CancellationToken, Task>? during)
    {
        _status = status;
        _body = body;
        _during = during;
    }

    public List<(Uri? Target, string? ApiKey)> Calls { get; } = [];

    public static StatusRecordingHandler AnsweringFixture(string statusFixture)
        => new(HttpStatusCode.OK, ProbeFixtures.Read(statusFixture), null);

    public static StatusRecordingHandler Reporting(
        string version, Func<CancellationToken, Task>? during = null)
        => new(
            HttpStatusCode.OK,
            $$"""{ "appName": "Whisparr", "version": "{{version}}", "branch": "develop" }""",
            during);

    public static StatusRecordingHandler RejectingTheKey()
        => new(HttpStatusCode.Unauthorized, "", null);

    public static StatusRecordingHandler ReachingNothing()
        => new(null, "", null);

    public ConnectionTester Tester()
    {
        var http = new HttpClient(this);
        WhisparrTransport.Configure(http);
        return new ConnectionTester(
            TestWhisparrClient.TransportOver(http, this), NullLogger<ConnectionTester>.Instance);
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Calls.Add((
            request.RequestUri,
            request.Headers.TryGetValues(WhisparrTransport.ApiKeyHeader, out var keys)
                ? keys.FirstOrDefault()
                : null));

        if (_during is not null)
        {
            await _during(cancellationToken);
        }

        return _status is { } status
            ? new HttpResponseMessage(status)
            {
                Content = new StringContent(_body, Encoding.UTF8, "application/json"),
            }
            : throw new HttpRequestException("nothing answered");
    }
}
