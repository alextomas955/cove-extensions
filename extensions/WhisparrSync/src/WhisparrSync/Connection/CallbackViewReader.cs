using System.Globalization;
using Cove.Core.Interfaces;
using Microsoft.AspNetCore.Http;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>Reads what the settings page shows of the import webhook, from what Cove stores of it.</summary>
/// <remarks>
/// Cove's configuration says whether its sign-in is on. While it is off, Cove reads a call from
/// outside this machine, which is what a delivery is, as an instance that anyone can reach: it turns
/// sign-in on, keeps it on, and refuses that call. Cove changes the setting while it runs, so it is
/// read for each answer and never kept.
/// </remarks>
internal sealed class CallbackViewReader(
    OptionsStore options,
    CallbackSecretPort secrets,
    CoveConfiguration configuration,
    ExtensionIdentity extension,
    TimeProvider clock)
{
    /// <summary>The webhook as stored. Whisparr is asked nothing.</summary>
    /// <remarks>
    /// The status is the one a registration or a setup check last recorded. The secret is minted on the
    /// first read that needs one, so the page can offer it before any registration exists.
    /// </remarks>
    public async Task<CallbackView> ReadAsync(HttpRequest request, CancellationToken ct)
    {
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var secret = await secrets.EnsureAsync(clock.GetUtcNow(), ct).ConfigureAwait(false);
        var connection = stored.Connection;
        // A stored host stands, so a request that arrives on another host does not move the address.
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

    // The host the browser reached Cove at, which Whisparr cannot necessarily reach. That is why the
    // address is editable.
    //
    // Cove runs no forwarded-headers middleware, so behind a reverse proxy the request carries the
    // proxy's hop to Cove: plain http, and no port when the proxy sets Host to $host. The forwarded
    // scheme and host are read here instead. They are trusted only this far: the value is a
    // suggestion shown to the caller, who holds the configure permission and can edit it.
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
