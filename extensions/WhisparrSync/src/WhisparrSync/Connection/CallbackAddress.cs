using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>
/// Builds the address Whisparr calls back on, and reads an edited one back into the part of it a user
/// is allowed to change.
/// </summary>
/// <remarks>
/// An edit is honoured up to where this extension's own route begins: scheme, host, port and path
/// prefix. A Cove behind a reverse proxy on a subpath needs the path prefix to produce a working
/// callback.
/// </remarks>
internal static class CallbackAddress
{
    /// <summary>The query parameter a hand-pasted address carries its secret in.</summary>
    public const string SecretQueryParameter = "s";

    /// <summary>The callback route, below what every route of this extension starts with.</summary>
    internal const string Route = "/callback";

    /// <summary>The route this extension mounts the inbound callback on, relative to the host root.</summary>
    public static string RouteFor(string extensionId) => ExtensionIdentity.RouteBaseOf(extensionId) + Route;

    /// <summary>
    /// The part of <paramref name="editedAddress"/> a user is allowed to change: scheme, host, port
    /// and path prefix, with this extension's own route and any secret removed.
    /// </summary>
    /// <remarks>
    /// Idempotent, so a saved and reloaded address does not drift. An address that is not an absolute
    /// http or https URL yields the empty string.
    /// </remarks>
    public static string HostPartOf(string? editedAddress, string extensionId)
    {
        var route = RouteFor(extensionId);
        if (string.IsNullOrWhiteSpace(editedAddress)
            || !Uri.TryCreate(editedAddress.Trim(), UriKind.Absolute, out var parsed)
            || !WhisparrTransport.IsAddressable(parsed))
        {
            return "";
        }

        // Authority carries no user-info, so credentials a user embedded cannot reach a log line, a
        // response body or the outbound request. It also omits a default port, so http://host:80 and
        // http://host reduce to one spelling.
        var authority = parsed.Scheme + Uri.SchemeDelimiter + parsed.Authority;
        var path = parsed.AbsolutePath;
        if (path.EndsWith(route, StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^route.Length];
        }

        return authority + path.TrimEnd('/');
    }

    /// <summary>The address to register, which carries no secret.</summary>
    /// <remarks>
    /// The secret travels in a request header the registration sets, because a query
    /// string is written to the access log of every proxy on the delivery path.
    /// </remarks>
    public static string WithoutSecret(string callbackHost, string extensionId)
        => callbackHost + RouteFor(extensionId);
}
