using System.Net;
using System.Text.Json;

namespace WhisparrSync.Providers;

internal enum ProviderOutcome
{
    /// <summary>No answer that says anything arrived, so the request can be sent again.</summary>
    Nothing,

    /// <summary>The provider turned the request down, and would do so again.</summary>
    Refused,

    KeyRefused,

    Answered,
}

internal readonly record struct ProviderSend(ProviderOutcome Outcome, JsonElement? Body = null)
{
    internal static ProviderSend Nothing => new(ProviderOutcome.Nothing);

    internal static ProviderSend Refused => new(ProviderOutcome.Refused);

    internal static ProviderSend KeyRefused => new(ProviderOutcome.KeyRefused);

    internal static ProviderSend Carrying(JsonElement body) => new(ProviderOutcome.Answered, body);

    // A 4xx is the provider's own answer about the request. A 408, a 429 and every 5xx can come
    // from a proxy, a rate limit or an overloaded server, so those are retried.
    internal static ProviderSend From(HttpStatusCode status)
        => (int)status switch
        {
            (int)HttpStatusCode.Unauthorized or (int)HttpStatusCode.Forbidden => KeyRefused,
            (int)HttpStatusCode.RequestTimeout or (int)HttpStatusCode.TooManyRequests => Nothing,
            >= 400 and < 500 => Refused,
            _ => Nothing,
        };
}
