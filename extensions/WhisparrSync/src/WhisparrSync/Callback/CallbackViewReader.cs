using System.Globalization;
using Cove.Core.Interfaces;
using Microsoft.AspNetCore.Http;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Callback;

/// <summary>
/// While Cove's sign-in is off, Cove reads a delivery as proof that anyone can reach it: it turns
/// sign-in on for good and refuses the call. Cove changes that setting while it runs, so it is read
/// for each answer and never kept.
/// </summary>
internal sealed class CallbackViewReader(
    OptionsStore options,
    CallbackSecretPort secrets,
    CoveConfiguration configuration,
    ExtensionIdentity extension,
    TimeProvider clock)
{
    /// <summary>
    /// As stored, with the status the last registration or setup check recorded. The first read
    /// mints the secret, so the page can show it before anything is registered.
    /// </summary>
    public async Task<CallbackView> ReadAsync(HttpRequest request, CancellationToken ct)
    {
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var secret = await secrets.EnsureAsync(clock.GetUtcNow(), ct).ConfigureAwait(false);
        var connection = stored.Connection;
        // A stored host stands, so a request that arrives on another host does not move the
        // address.
        var host = stored.CallbackHost.Length > 0 ? stored.CallbackHost : RequestHostOf(request);
        return new CallbackView(
            connection?.CallbackRegistration ?? RegistrationStatus.NotCheckedYet,
            CallbackAddress.WithoutSecret(host, extension.Id),
            WebhookBody.SecretHeaderName,
            secret,
            connection?.LastCallbackSecretPosition,
            connection?.LastImportAtUtc,
            Refusal: null,
            configuration.Auth.Enabled,
            host,
            Unreached: []);
    }

    // The host the browser reached Cove at, which Whisparr may not reach, so the user can edit it.
    //
    // Cove runs no forwarded-headers middleware, so behind a reverse proxy the request carries the
    // proxy's own scheme and host, and the forwarded ones are read here. They are trusted only as a
    // suggestion.
    private static string RequestHostOf(HttpRequest request)
    {
        var forwardedScheme = FirstForwarded(request.Headers["X-Forwarded-Proto"])?.ToLowerInvariant();
        var scheme = forwardedScheme is "http" or "https" ? forwardedScheme : request.Scheme;
        var host = FirstForwarded(request.Headers["X-Forwarded-Host"]) is { } forwardedHost
            && Uri.TryCreate($"{scheme}://{forwardedHost}", UriKind.Absolute, out var parsed)
            && parsed.PathAndQuery == "/"
            && parsed.Fragment.Length == 0
            && parsed.UserInfo.Length == 0
                ? parsed.Authority
                : request.Host.ToString();
        return string.Create(
            CultureInfo.InvariantCulture, $"{scheme}://{host}{request.PathBase}").TrimEnd('/');
    }

    // Each proxy in a chain appends its own value, so the first is what the browser asked for.
    private static string? FirstForwarded(string? header)
        => header?.Split(',')[0].Trim() is { Length: > 0 } first ? first : null;
}
