using Microsoft.Extensions.DependencyInjection;
using Whisparr5.Net;
using Whisparr5.Net.Client;

namespace WhisparrSync.Whisparr;

// The instance's request surface, from the generated Whisparr client. That client fixes its
// address and key at registration and both are settings a person edits, so one registration is held
// per address-and-key pair rather than one per process.
//
// The redirect cap, the read bound and the target's budget are applied to every typed client the
// registration creates. None is the generated client's default; each is stated on WhisparrTransport.
internal sealed class WhisparrGateway : IDisposable
{
    private readonly GeneratedClientRegistry _registry;

    public WhisparrGateway(Func<HttpMessageHandler>? primaryHandler = null)
    {
        var handler = primaryHandler ?? WhisparrTransport.CreateHandler;
        _registry = new GeneratedClientRegistry(target => Register(target, handler));
    }

    // Held open for as long as the request it serves is sending, so the registration behind it is
    // not discarded from under that request.
    public GeneratedClientRegistry.Lease For(WhisparrTarget target) => _registry.Reach(target);

    // Status and body are taken as received. The generated accessor deserialises on exactly one
    // status and answers null on every other, which would lose the difference between a refusal and
    // an empty answer.
    public static WhisparrResponse Answered(IApiResponse answered)
    {
        ArgumentNullException.ThrowIfNull(answered);

        return new WhisparrResponse(
            (int)answered.StatusCode,
            answered.ContentHeaders?.ContentType?.ToString(),
            answered.RawContent ?? string.Empty);
    }

    public void Dispose() => _registry.Dispose();

    private static ServiceProvider Register(WhisparrTarget target, Func<HttpMessageHandler> handler)
    {
        var services = new ServiceCollection();
        services.AddWhisparr5(new Whisparr5Options
        {
            BaseUrl = target.BaseAddress.ToString(),
            ApiKey = target.ApiKey,
            ConfigureHttpClient = builder => builder
                .ConfigurePrimaryHttpMessageHandler(handler)
                .AddHttpMessageHandler(static () =>
                    new BoundedResponseHandler(WhisparrTransport.MaxResponseBytes))
                .ConfigureHttpClient(client => client.Timeout = target.Budget),
        });

        return services.BuildServiceProvider();
    }
}

// The whole record is the registry cache key by value. The key is part of it because a key edited
// against the same address is a different registration. The budget is part of it because
// HttpClient.Timeout cannot change once a client has been used, so a second budget against the same
// address needs a registration of its own.
internal readonly record struct WhisparrTarget(Uri BaseAddress, string ApiKey, TimeSpan Budget)
{
    public WhisparrTarget(Uri baseAddress, string apiKey)
        : this(baseAddress, apiKey, WhisparrTransport.RequestTimeout)
    {
    }
}
