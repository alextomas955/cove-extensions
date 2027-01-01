using WhisparrSync.Whisparr;

namespace WhisparrSync.Callback;

internal static class CallbackAddress
{
    public const string SecretQueryParameter = "s";

    /// <summary>Only on an address that Whisparr tests, never on one that it is given to keep.</summary>
    public const string TestQueryParameter = "test";

    /// <summary>Below the base of every route of this extension.</summary>
    internal const string Route = "/callback";

    public static string RouteFor(string extensionId) => ExtensionIdentity.RouteBaseOf(extensionId) + Route;

    /// <summary>
    /// The part a user may change: scheme, host, port and path prefix, without this extension's
    /// route and any secret. Cove behind a proxy on a subpath needs the prefix. Empty for an
    /// address that is not an absolute http or https URL.
    /// </summary>
    public static string HostPartOf(string? editedAddress, string extensionId)
    {
        var route = RouteFor(extensionId);
        if (string.IsNullOrWhiteSpace(editedAddress)
            || !Uri.TryCreate(editedAddress.Trim(), UriKind.Absolute, out var parsed)
            || !WhisparrTransport.IsAddressable(parsed))
        {
            return "";
        }

        // Authority carries no user-info, so credentials in the address cannot reach a log line, a
        // response or a request. It also omits a default port.
        var authority = parsed.Scheme + Uri.SchemeDelimiter + parsed.Authority;
        var path = parsed.AbsolutePath;
        if (path.EndsWith(route, StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^route.Length];
        }

        return authority + path.TrimEnd('/');
    }

    /// <summary>
    /// The secret travels in a header, because every proxy on the way logs the address.
    /// </summary>
    public static string WithoutSecret(string callbackHost, string extensionId)
        => callbackHost + RouteFor(extensionId);
}
