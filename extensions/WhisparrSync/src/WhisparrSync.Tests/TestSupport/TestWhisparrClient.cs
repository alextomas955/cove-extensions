using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

// The generated client stands up an HttpClient of its own, so the handler under test is supplied to
// it as well as to the transport: supplying it to one would record part of the requests and assert
// on that part. The answer is the instance bound to one address and key, because a member takes
// neither.
internal static class TestWhisparrClient
{
    public static Uri Instance { get; } = new("http://whisparr:6969/");

    public const string ApiKey = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";

    public static IWhisparrClient Over(
        HttpClient http,
        HttpMessageHandler? handler = null,
        Uri? baseAddress = null,
        string? apiKey = null)
        => SourceOver(http, handler)(new WhisparrBinding(baseAddress ?? Instance, apiKey ?? ApiKey));

    public static IWhisparrClient Over(
        HttpMessageHandler handler,
        Uri? baseAddress = null,
        string? apiKey = null)
    {
        var http = new HttpClient(handler);
        WhisparrTransport.Configure(http);
        return Over(http, handler, baseAddress, apiKey);
    }

    // Binds an instance over the shipped transport, the way ConfigureServices registers the source.
    public static WhisparrClientSource SourceOver(HttpClient http, HttpMessageHandler? handler = null)
    {
        var transport = TransportOver(http, handler);
        return binding => new WhisparrInstance(binding, transport, NullLogger.Instance);
    }

    // Answers one client whatever binding is asked for.
    public static WhisparrClientSource SourceOf(IWhisparrClient client) => _ => client;

    public static WhisparrTransport TransportOver(
        HttpClient http, HttpMessageHandler? handler = null)
        => new(
            http,
            RegistryOver(handler is null ? WhisparrTransport.CreateHandler : () => handler),
            NullLogger<WhisparrTransport>.Instance);

    // Registered the way ConfigureServices registers, over the handler a case supplies.
    public static GeneratedClientRegistry RegistryOver(Func<HttpMessageHandler> primary)
        => new(target => WhisparrTransport.Register(target, primary));
}
