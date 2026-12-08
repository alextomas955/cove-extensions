using Microsoft.Extensions.Logging;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Providers;

// The paced, bounded request a catalogue makes and the attempts around it. A catalogue supplies its
// request and how it reads an answer.
internal sealed class ProviderExchange(
    HttpClient http, ProviderPacer pacer, ILogger log, string providerName)
{
    // An answer the provider stated ends the attempts.
    internal async Task<ProviderSend> AskAsync(
        int maxRequestsPerMinute,
        Func<HttpRequestMessage> compose,
        Func<HttpResponseMessage, string, ProviderSend> read,
        CancellationToken ct)
    {
        var attempts = WhisparrRetryPolicy.ReadAttempts;
        var sent = ProviderSend.Nothing;
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            sent = await TrySendAsync(maxRequestsPerMinute, compose, read, ct).ConfigureAwait(false);
            if (sent.Body is not null || sent.WasDefinite)
            {
                return sent;
            }
        }

        return sent;
    }

    private async Task<ProviderSend> TrySendAsync(
        int maxRequestsPerMinute,
        Func<HttpRequestMessage> compose,
        Func<HttpResponseMessage, string, ProviderSend> read,
        CancellationToken ct)
    {
        if (!await pacer.WaitForTurnAsync(maxRequestsPerMinute, ct).ConfigureAwait(false))
        {
            return ProviderSend.Nothing;
        }

        using var request = compose();

        // The whole attempt is bounded here, headers and body alike. The client's own timeout stops
        // at the headers once the body is asked for separately.
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
        attempt.CancelAfter(http.Timeout);

        try
        {
            using var response = await http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, attempt.Token)
                .ConfigureAwait(false);

            var answered = await BoundedBody.ReadTextAsync(response.Content, attempt.Token)
                .ConfigureAwait(false);
            if (answered is null)
            {
                WhisparrSyncLog.ProviderAnswerBeyondReadBound(
                    log, providerName, WhisparrTransport.MaxResponseBytes);
                return ProviderSend.Nothing;
            }

            return read(response, answered);
        }
        catch (Exception failure) when (
            failure is HttpRequestException or IOException
            || (failure is OperationCanceledException && !ct.IsCancellationRequested))
        {
            WhisparrSyncLog.ProviderReadContained(
                log, providerName, WhisparrSyncLog.Classify(failure));
            return ProviderSend.Nothing;
        }
    }
}
