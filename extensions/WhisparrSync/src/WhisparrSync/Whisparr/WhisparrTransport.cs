using System.Net.Mime;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Whisparr5.Net;
using Whisparr5.Net.Client;

namespace WhisparrSync.Whisparr;

// What every outbound request crosses. The bounds live here as one set, so an attempt's timeout, its
// redirect cap and the size of answer that will be read are stated once.
internal sealed class WhisparrTransport(
    IHttpClientFactory clients, IServiceProvider services, ILogger<WhisparrTransport> log)
{
    // Every answer read through this client is held whole within MaxResponseBytes.
    internal const string BoundedClient = "WhisparrSync.Whisparr";

    // An answer read through this one is consumed as it arrives, and its reader sets the bound.
    internal const string StreamingClient = "WhisparrSync.Whisparr.Streaming";

    // The header the instance authenticates an API request with.
    internal const string ApiKeyHeader = "X-Api-Key";

    // A login redirect is a real deployment; an unbounded chain of them is not.
    internal const int MaxRedirects = 3;

    // Only a read is re-issued, because re-issuing one creates nothing. Every other request is sent
    // once: a second attempt after an answer that did not arrive would act twice, and a second
    // search is a second download.
    internal const int ReadAttempts = 2;

    // How much of one answer is held in memory before it is refused. Exceeding it answers
    // WhisparrOutcome.TooLarge with no body, never a short body that would parse as a valid page.
    internal const long MaxResponseBytes = 8L * 1024 * 1024;

    // How much of one entity's works answer is read as it streams. A recorded v5 row with a
    // full-length overview is about 2.3 KB, so a studio of 15,000 scenes answers about 34 MB. Set
    // near four times that, so a real large studio reads whole and a broken or hostile instance
    // cannot hold an unbounded answer in memory.
    internal const long MaxWorksResponseBytes = 128L * 1024 * 1024;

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

    // One handler for each of the two clients, however many addresses are asked: the address, the key
    // and the time limit are a setting a person edits, so each request brings its own.
    internal static void Register(IServiceCollection services)
    {
        // Registers what the generated classes are made from: their JSON options and their events.
        _ = new HostConfiguration(services);

        services.AddHttpClient(StreamingClient).ConfigurePrimaryHttpMessageHandler(CreateHandler);
        services.AddHttpClient(BoundedClient)
            .ConfigurePrimaryHttpMessageHandler(CreateHandler)
            .AddHttpMessageHandler(static provider => new BoundedResponseHandler(
                MaxResponseBytes, provider.GetRequiredService<ILogger<BoundedResponseHandler>>()));
        services.AddSingleton<WhisparrTransport>();
    }

    // Certificate validation stays at its default, so a self-signed Whisparr reports as unreachable
    // rather than every instance's identity becoming unverifiable.
    internal static HttpMessageHandler CreateHandler()
        => new SameInstanceRedirectHandler(
            MaxRedirects, new SocketsHttpHandler { AllowAutoRedirect = false });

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

    // The read a connection test takes, whose binding names no stored connection. Returns whatever the
    // instance answered, a non-success status included: classifying the answer belongs to the caller.
    internal Task<WhisparrAnswer<StatusBody>> ReadStatusAsync(WhisparrBinding binding, CancellationToken ct)
        => ReadAsync(() => GeneratedSendAsync(
            binding,
            RequestTimeout,
            (Whisparr5.Net.Api.SystemApi api) => api.GetSystemStatusAsync(ct),
            answered => new StatusBody(
                answered.ContentHeaders?.ContentType?.ToString(), answered.RawContent ?? string.Empty)));

    // Every read that is asked again where no whole answer arrived. Asking again creates nothing, and
    // the failure of the last attempt is the caller's.
    internal static async Task<TResult> ReadAsync<TResult>(Func<Task<TResult>> send)
    {
        var attempt = 1;
        while (true)
        {
            try
            {
                return await send().ConfigureAwait(false);
            }
            catch (Exception failure)
                when (attempt < ReadAttempts && failure is HttpRequestException or IOException)
            {
                // No whole answer arrived, which is the one failure a read may be re-issued after.
                attempt++;
            }
        }
    }

    // Sent once: a request whose answer did not arrive is not the same as one that says nothing
    // happened. ReadAsync is the one caller that re-issues it.
    internal Task<WhisparrAnswer<string>> GeneratedSendAsync<TApi, TResponse>(
        WhisparrBinding binding, TimeSpan budget, Func<TApi, Task<TResponse>> call)
        where TApi : class
        where TResponse : IApiResponse
        => GeneratedSendAsync(binding, budget, call, answered => answered.RawContent ?? string.Empty);

    // Status and body are taken as received. The generated accessor deserialises on exactly one
    // status and answers null on every other, which would lose the difference between a refusal and
    // an empty answer.
    private Task<WhisparrAnswer<TBody>> GeneratedSendAsync<TApi, TResponse, TBody>(
        WhisparrBinding binding,
        TimeSpan budget,
        Func<TApi, Task<TResponse>> call,
        Func<IApiResponse, TBody> body)
        where TApi : class
        where TResponse : IApiResponse
        => WithinTheBoundAsync(binding, budget, async client =>
        {
            var answered = await call(
                // It logs each request and each failure itself, and what contains a failure logs it here.
                ActivatorUtilities.CreateInstance<TApi>(
                    services, NullLogger<TApi>.Instance, client, new KeyProvider(binding.ApiKey)))
                .ConfigureAwait(false);
            return Answered((int)answered.StatusCode, body(answered));
        });

    private async Task<WhisparrAnswer<TBody>> WithinTheBoundAsync<TBody>(
        WhisparrBinding binding, TimeSpan budget, Func<HttpClient, Task<WhisparrAnswer<TBody>>> send)
    {
        using var client = ClientFor(BoundedClient, binding, budget);
        try
        {
            return await send(client).ConfigureAwait(false);
        }
        catch (AnswerTooLargeException beyond)
        {
            // The status the instance answered with, carried on the failure, and no body: the body a
            // short read produced would parse as a valid answer.
            WhisparrSyncLog.ResponseBeyondReadBound(log, binding.BaseAddress.Host, MaxResponseBytes);
            return new WhisparrAnswer<TBody>(WhisparrOutcome.TooLarge, beyond.StatusCode, default);
        }
    }

    // The factory answers a new client over the one handler each time, so its settings are this
    // request's alone.
    private HttpClient ClientFor(string name, WhisparrBinding binding, TimeSpan budget)
    {
        var client = clients.CreateClient(name);
        client.BaseAddress = binding.BaseAddress;
        client.Timeout = budget;
        return client;
    }

    private static WhisparrAnswer<TBody> Answered<TBody>(int statusCode, TBody body)
        => new(WhisparrAnswer.OutcomeOf(statusCode), statusCode, body);

    // For a read whose rows are consumed as they arrive. The bounded send buffers a whole answer
    // within the read bound, which a list whose length grows with the library cannot be held in.
    // The client's own time limit ends with the headers here, so the attempt is bounded beside it.
    internal async Task<TResult> StreamAsync<TResult>(
        WhisparrBinding binding,
        string path,
        TimeSpan budget,
        Func<HttpResponseMessage, CancellationToken, Task<TResult>> consume,
        CancellationToken ct)
    {
        using var client = ClientFor(StreamingClient, binding, budget);
        using var request = Compose(HttpMethod.Get, binding, path, null);
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
        attempt.CancelAfter(budget);

        using var response = await client
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, attempt.Token)
            .ConfigureAwait(false);
        return await consume(response, attempt.Token).ConfigureAwait(false);
    }

    // Sent once, for the reason GeneratedSendAsync gives.
    internal Task<WhisparrAnswer<string>> SendAsync(
        WhisparrBinding binding,
        HttpMethod method,
        string path,
        JsonNode? body,
        TimeSpan budget,
        CancellationToken ct)
        => WithinTheBoundAsync(binding, budget, async client =>
        {
            using var request = Compose(method, binding, path, body);
            using var response = await client.SendAsync(request, ct).ConfigureAwait(false);
            return Answered(
                (int)response.StatusCode,
                await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        });

    private static HttpRequestMessage Compose(
        HttpMethod method, WhisparrBinding binding, string path, JsonNode? body)
    {
        var request = new HttpRequestMessage(method, RequestUri(binding.BaseAddress, path));
        request.Headers.Add(ApiKeyHeader, binding.ApiKey);
        if (body is not null)
        {
            request.Content = new StringContent(
                body.ToJsonString(), Encoding.UTF8, MediaTypeNames.Application.Json);
        }

        return request;
    }

    // The package has a provider of its own and does not publish it. The prefix is empty because the
    // instance answers a key behind a scheme name with 401.
    private sealed class KeyProvider(string apiKey) : TokenProvider<ApiKeyToken>
    {
        private readonly ApiKeyToken _key = new(apiKey, ClientUtils.ApiKeyHeader.X_Api_Key, prefix: "");

        protected override ValueTask<ApiKeyToken> GetAsync(
            string header = "", CancellationToken cancellation = default)
            => new(_key);
    }
}

/// <summary>The body of a status answer, and the content type header as it arrived.</summary>
/// <remarks>A rejected key answers with no content type.</remarks>
internal sealed record StatusBody(string? ContentType, string Body);
