using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

// The generated client stands up an HttpClient of its own, so the handler under test is supplied to
// it as well as to the transport: supplying it to one would record part of the requests and assert
// on that part. The bound on one attempt is read off the supplied client for the same reason. The
// answer is the instance bound to one address and key, because a member takes neither.
internal static class TestWhisparrClient
{
    public static Uri Instance { get; } = new("http://whisparr:6969/");

    public const string ApiKey = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";

    public static IWhisparrClient Over(
        HttpClient http,
        HttpMessageHandler? handler = null,
        ILogger? log = null,
        Uri? baseAddress = null,
        string? apiKey = null)
        => FactoryOver(http, handler, log)
            .Bound(new WhisparrBinding(baseAddress ?? Instance, apiKey ?? ApiKey));

    public static IWhisparrClient Over(
        HttpMessageHandler handler,
        ILogger? log = null,
        Uri? baseAddress = null,
        string? apiKey = null)
    {
        var http = new HttpClient(handler);
        WhisparrTransport.Configure(http);
        return Over(http, handler, log, baseAddress, apiKey);
    }

    public static WhisparrInstanceFactory FactoryOver(
        HttpClient http, HttpMessageHandler? handler = null, ILogger? log = null)
    {
        var gateway = GatewayOver(http, handler);
        return new WhisparrInstanceFactory(
            new WhisparrTransport(http, gateway, log ?? NullLogger.Instance),
            gateway,
            log ?? NullLogger.Instance);
    }

    public static WhisparrTransport TransportOver(
        HttpClient http, HttpMessageHandler? handler = null, ILogger? log = null)
        => new(http, GatewayOver(http, handler), log ?? NullLogger.Instance);

    private static WhisparrGateway GatewayOver(HttpClient http, HttpMessageHandler? handler)
    {
        Func<HttpMessageHandler> primary =
            handler is null ? WhisparrTransport.CreateHandler : () => handler;
        return new WhisparrGateway(primary, client => client.Timeout = http.Timeout);
    }
}
