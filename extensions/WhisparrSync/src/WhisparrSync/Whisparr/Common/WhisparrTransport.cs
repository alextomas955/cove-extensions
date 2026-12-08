using System.Net.Mime;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Whisparr5.Net.Client;
using WhisparrSync.Contracts;

namespace WhisparrSync.Whisparr;

// What every outbound request crosses. The bounds live here as one set, so an attempt's timeout, its
// redirect cap and the size of answer that will be read are stated once.
internal sealed class WhisparrTransport(HttpClient http, WhisparrGateway gateway, ILogger log)
{
    // The header the instance authenticates an API request with.
    internal const string ApiKeyHeader = "X-Api-Key";

    // Relative, so it composes onto a base address carrying a URL base (a reverse-proxy subpath).
    internal const string NotificationPath = "api/v5/notification";

    // The member naming the verb on a composed command body.
    private const string CommandNameProperty = "name";

    // Newest-first is the only order a walk that stops at a stored position can read, so the order
    // belongs to the verb rather than to a call.
    internal const string NewestFirstSortKey = "date";

    // A login redirect is a real deployment; an unbounded chain of them is not.
    internal const int MaxRedirects = 3;

    // How much of one answer is held in memory before it is refused. Exceeding it answers
    // MonitorRefusalKind.AnswerTooLargeToRead with an empty body, never a short body that would
    // parse as a valid page.
    internal const long MaxResponseBytes = 8L * 1024 * 1024;

    // How long one attempt may take before it is reported as unreachable.
    internal static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

    // A read of everything an instance holds, or of a whole library folder, is answered only once
    // the instance has built all of it, so its cost grows with the holdings rather than signalling it
    // cannot be reached. Set well above that, and below where a waiting reader reads it as hung.
    internal static readonly TimeSpan LibraryReadTimeout = TimeSpan.FromSeconds(120);

    // Checked before any request, so a file: or ftp: address is refused rather than handed to a
    // handler that would act on it.
    internal static bool IsAddressable(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return address.IsAbsoluteUri
            && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps);
    }

    // The settings every request through this transport is made under. The timeout set here bounds
    // a whole attempt: the framework's own ends at the headers once the body is asked for
    // separately, so the send reads this value and bounds both phases.
    internal static void Configure(HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        client.Timeout = RequestTimeout;
    }

    // Certificate validation stays at its default, so a self-signed Whisparr reports as unreachable
    // rather than every instance's identity becoming unverifiable.
    internal static HttpMessageHandler CreateHandler()
        => new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = MaxRedirects,
        };

    internal static bool IsSuccess(int statusCode) => statusCode is >= 200 and < 300;

    // A refusal the send read for itself outranks the status, the rule MonitoringProjector.Classify
    // applies too. An answer past the read bound arrives with whatever status the instance gave, so
    // a success one, and an empty body: parsing it would report the entity as absent and lose the
    // reason the send established.
    internal static bool Refused(WhisparrResponse answered)
        => answered.Refusal is not MonitorRefusalKind.None || !IsSuccess(answered.StatusCode);

    // The verb travels as the call's own argument, so the composed body carries it and the payload
    // does not.
    internal static (string Name, JsonObject Payload) VerbAndPayload(JsonObject command)
    {
        var name = (string?)command[CommandNameProperty]
            ?? throw new ArgumentException("A command names no verb.", nameof(command));

        var payload = (JsonObject)command.DeepClone();
        payload.Remove(CommandNameProperty);
        return (name, payload);
    }

    // Without a trailing separator the instance reads the spelling as a partial name and answers
    // the names its parent holds that start with it. The separator already in the spelling is the
    // one appended, so a path rooted on a drive letter keeps its own.
    internal static string WithTrailingSeparator(string directory)
    {
        if (directory.EndsWith('/') || directory.EndsWith('\\'))
        {
            return directory;
        }

        return directory + (directory.Contains('\\') ? '\\' : '/');
    }

    // Relative-Uri composition drops the last segment of a base that does not end in a separator,
    // which would turn a URL base of /whisparr into a request at the site root instead.
    internal static Uri RequestUri(Uri baseAddress, string path)
    {
        var builder = new UriBuilder(baseAddress);
        if (!builder.Path.EndsWith('/'))
        {
            builder.Path += '/';
        }

        return new Uri(builder.Uri, path);
    }

    // The read a connection test takes before any binding exists, so it cannot sit on an instance
    // bound to one. Returns whatever the instance answered, a non-success status included:
    // classifying the answer belongs to the caller.
    internal Task<WhisparrResponse> ReadStatusAsync(
        Uri baseAddress, string apiKey, CancellationToken ct)
        => GeneratedReadAsync(
            new WhisparrTarget(baseAddress, apiKey),
            api => api.Api<Whisparr5.Net.Api.ISystemApi>().GetSystemStatusAsync(ct));

    // The read class through the generated client. Re-issuing a read creates nothing, so a read is
    // the only request granted more than one attempt. The last attempt is the plain send, so its
    // failure propagates rather than being counted again.
    internal async Task<WhisparrResponse> GeneratedReadAsync<TResponse>(
        WhisparrTarget target, Func<WhisparrApis, Task<TResponse>> call)
        where TResponse : IApiResponse
    {
        var attempts = WhisparrRetryPolicy.ReadAttempts;
        for (var attempt = 1; attempt < attempts; attempt++)
        {
            try
            {
                return await GeneratedSendAsync(target, call).ConfigureAwait(false);
            }
            catch (Exception failure) when (failure is HttpRequestException or IOException)
            {
                // No whole answer arrived, which is the one failure a read may be re-issued after.
            }
        }

        return await GeneratedSendAsync(target, call).ConfigureAwait(false);
    }

    // Sent once: a request whose answer did not arrive is not the same as one that says nothing
    // happened. GeneratedReadAsync is the one caller that re-issues it.
    internal async Task<WhisparrResponse> GeneratedSendAsync<TResponse>(
        WhisparrTarget target, Func<WhisparrApis, Task<TResponse>> call)
        where TResponse : IApiResponse
    {
        try
        {
            using var apis = gateway.For(target);
            return WhisparrGateway.Answered(await call(apis).ConfigureAwait(false));
        }
        catch (AnswerTooLargeException beyond)
        {
            // The status the instance answered with, carried on the failure, and an empty body:
            // the body a short read produced would parse as a valid answer.
            WhisparrSyncLog.ResponseBeyondReadBound(log, target.BaseAddress.Host, MaxResponseBytes);
            return new WhisparrResponse(beyond.StatusCode, null, string.Empty)
            {
                Refusal = MonitorRefusalKind.AnswerTooLargeToRead,
            };
        }
    }

    // For a read whose rows are consumed as they arrive. The bounded send buffers a whole answer
    // within the read bound, which a list whose length grows with the library cannot be held in.
    // The attempt bound covers the consume as well as the headers. Sent once.
    internal async Task<TResult> StreamAsync<TResult>(
        Uri baseAddress,
        string apiKey,
        string path,
        Func<HttpResponseMessage, CancellationToken, Task<TResult>> consume,
        CancellationToken ct)
    {
        using var request = Compose(HttpMethod.Get, baseAddress, apiKey, path, null);
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
        attempt.CancelAfter(http.Timeout);

        using var response = await http
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, attempt.Token)
            .ConfigureAwait(false);
        return await consume(response, attempt.Token).ConfigureAwait(false);
    }

    // Sent once, for the reason GeneratedSendAsync gives.
    internal async Task<WhisparrResponse> SendAsync(
        Uri baseAddress, string apiKey, HttpMethod method, string path, JsonNode? body, CancellationToken ct)
    {
        using var request = Compose(method, baseAddress, apiKey, path, body);

        // The whole attempt is bounded here, headers and body alike: the client's own timeout stops
        // at the headers once the body is asked for separately, so a body phase left to it runs
        // until the instance gives up. The number is read off the client, so one setting bounds one
        // attempt.
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
        attempt.CancelAfter(http.Timeout);

        try
        {
            using var response = await http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, attempt.Token)
                .ConfigureAwait(false);
            var contentType = response.Content.Headers.ContentType?.ToString();

            // Read here rather than by a bounding handler on this client, because the exclusions
            // read streams its answer through the same client.
            var answered = await BoundedBody.ReadTextAsync(response.Content, attempt.Token)
                .ConfigureAwait(false);

            if (answered is null)
            {
                WhisparrSyncLog.ResponseBeyondReadBound(log, baseAddress.Host, MaxResponseBytes);
                return new WhisparrResponse((int)response.StatusCode, contentType, string.Empty)
                {
                    Refusal = MonitorRefusalKind.AnswerTooLargeToRead,
                };
            }

            return new WhisparrResponse((int)response.StatusCode, contentType, answered);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Reported as the framework reports its own timeout, so a caller classifying the
            // failure need not know where the bound lives. A shutdown fails the filter and
            // propagates as itself, which keeps it classified as cancelled rather than as a verdict
            // about the instance.
            throw new TaskCanceledException(
                "The request outlived the bound on one attempt.", new TimeoutException(), attempt.Token);
        }
    }

    private static HttpRequestMessage Compose(
        HttpMethod method, Uri baseAddress, string apiKey, string path, JsonNode? body)
    {
        var request = new HttpRequestMessage(method, RequestUri(baseAddress, path));
        request.Headers.Add(ApiKeyHeader, apiKey);
        if (body is not null)
        {
            request.Content = new StringContent(
                body.ToJsonString(), Encoding.UTF8, MediaTypeNames.Application.Json);
        }

        return request;
    }
}
