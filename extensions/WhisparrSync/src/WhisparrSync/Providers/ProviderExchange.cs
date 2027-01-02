using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using WhisparrSync.Diagnostics;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Providers;

// The paced, bounded request a catalogue makes, and its retries. The object an answer holds is
// disposed once it is read, so a catalogue clones what it keeps.
internal sealed class ProviderExchange(
    HttpClient http, ProviderPacer pacer, ILogger log, string providerName)
{
    // StashDB requires an app other than Stash to name itself, and ThePornDB asks for it.
    private const string AppName = "WhisparrSync (Cove extension)";

    // An answer the provider stated ends the attempts.
    internal async Task<ProviderSend> AskAsync(
        int maxRequestsPerMinute,
        Func<HttpRequestMessage> compose,
        Func<JsonElement, ProviderSend> read,
        CancellationToken ct)
    {
        var attempts = WhisparrTransport.ReadAttempts;
        var sent = ProviderSend.Nothing;
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            sent = await TrySendAsync(maxRequestsPerMinute, compose, read, ct).ConfigureAwait(false);
            if (sent.Outcome is not ProviderOutcome.Nothing)
            {
                return sent;
            }
        }

        return sent;
    }

    private async Task<ProviderSend> TrySendAsync(
        int maxRequestsPerMinute,
        Func<HttpRequestMessage> compose,
        Func<JsonElement, ProviderSend> read,
        CancellationToken ct)
    {
        if (!await pacer.WaitForTurnAsync(providerName, maxRequestsPerMinute, ct).ConfigureAwait(false))
        {
            return ProviderSend.Nothing;
        }

        using var request = compose();
        request.Headers.UserAgent.ParseAdd(AppName);

        // Bounds the headers and the body together. The client's own timeout stops at the headers
        // once the body is asked for separately.
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
        attempt.CancelAfter(http.Timeout);

        try
        {
            using var response = await http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, attempt.Token)
                .ConfigureAwait(false);

            // A failure status decides alone. ThePornDB sends its refusal member under its rate
            // limit too, so a body read first would refuse a failure that passes.
            if (!response.IsSuccessStatusCode)
            {
                // ThePornDB answers so for each scene it does not have.
                WhisparrSyncLog.ProviderAnsweredWith(
                    log,
                    response.StatusCode is HttpStatusCode.NotFound ? LogLevel.Debug : LogLevel.Warning,
                    providerName,
                    (int)response.StatusCode);
                if (response.StatusCode is HttpStatusCode.TooManyRequests)
                {
                    pacer.PauseFor(providerName, response.Headers.RetryAfter);
                }

                return ProviderSend.From(response.StatusCode);
            }

            await response.Content.LoadIntoBufferAsync(WhisparrTransport.MaxResponseBytes, attempt.Token)
                .ConfigureAwait(false);
            return Read(await response.Content.ReadAsStringAsync(attempt.Token).ConfigureAwait(false), read);
        }
        catch (HttpRequestException beyond)
            when (beyond.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
        {
            WhisparrSyncLog.ProviderAnswerBeyondReadBound(
                log, providerName, WhisparrTransport.MaxResponseBytes);
            return ProviderSend.Nothing;
        }
        catch (Exception failure)
            // The second is an answer in a character set the framework does not know.
            when (OutboundFailure.Contained(failure, ct)
                || failure is InvalidOperationException { InnerException: ArgumentException })
        {
            WhisparrSyncLog.ProviderReadContained(
                log, providerName, WhisparrSyncLog.Classify(failure));
            return ProviderSend.Nothing;
        }
    }

    private ProviderSend Read(string body, Func<JsonElement, ProviderSend> read)
    {
        JsonDocument parsed;
        try
        {
            parsed = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            WhisparrSyncLog.ProviderAnswerNotJson(log, providerName);
            return ProviderSend.Nothing;
        }

        using (parsed)
        {
            return parsed.RootElement.ValueKind == JsonValueKind.Object
                ? read(parsed.RootElement)
                : ProviderSend.Nothing;
        }
    }
}
