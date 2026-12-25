using System.Net;

namespace WhisparrSync.Whisparr;

// The framework's own redirect sends every header but Authorization on to whatever host an answer
// names, so it would hand the API key to that host. It also re-sends a POST as a GET after a 301 or
// a 302, and a write that was lost that way answers as a success.
//
// A redirect that would do either is returned as the answer. The status is not a success, so the
// request reads as refused.
internal sealed class SameInstanceRedirectHandler(int maxRedirects, HttpMessageHandler inner)
    : DelegatingHandler(inner)
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        for (var followed = 0; followed < maxRedirects; followed++)
        {
            if (Followed(request, response) is not { } next)
            {
                break;
            }

            response.Dispose();
            request.RequestUri = next;
            response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }

        return response;
    }

    private static Uri? Followed(HttpRequestMessage request, HttpResponseMessage response)
    {
        var keepsTheMethod = response.StatusCode
            is HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;
        var readsElsewhere = request.Method == HttpMethod.Get && response.StatusCode
            is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther;

        return (keepsTheMethod || readsElsewhere)
            && request.RequestUri is { } sent
            && response.Headers.Location is { } location
            && new Uri(sent, location) is var next
            && IsSameInstance(sent, next)
                ? next
                : null;
    }

    // A move to https on the same host is a proxy asking for the encrypted address of the same
    // instance. Any other port is another program.
    private static bool IsSameInstance(Uri sent, Uri next)
        => string.Equals(sent.Host, next.Host, StringComparison.OrdinalIgnoreCase)
            && ((sent.Scheme == next.Scheme && sent.Port == next.Port)
                || (sent.Scheme == Uri.UriSchemeHttp && next.Scheme == Uri.UriSchemeHttps));
}
