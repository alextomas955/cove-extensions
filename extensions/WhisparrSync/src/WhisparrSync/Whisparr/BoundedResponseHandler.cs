using Microsoft.Extensions.Logging;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Whisparr;

/// <summary>
/// An answer was longer than this extension holds in memory. Not an <see
/// cref="HttpRequestException"/>, which would be classified as a Whisparr that was never reached.
/// </summary>
internal sealed class AnswerTooLargeException : Exception
{
    private const string Reason = "The answer was longer than this product will read.";

    public AnswerTooLargeException(int statusCode)
        : base(Reason)
        => StatusCode = statusCode;

    public int StatusCode { get; }
}

// The generated client reads a whole body with no bound of its own, so the bound is applied before
// it sees the content. A body past it is discarded, because a refused add answers with a full stack
// trace.
internal sealed class BoundedResponseHandler(long maxBytes, ILogger log) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        try
        {
            await response.Content.LoadIntoBufferAsync(maxBytes, cancellationToken).ConfigureAwait(false);
            _ = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException failure)
            when (failure.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
        {
            var answered = (int)response.StatusCode;
            response.Dispose();
            throw new AnswerTooLargeException(answered);
        }
        catch (InvalidOperationException)
        {
            // The answer names a character set the framework does not know. The status still says
            // whether the request was taken, so only the body is dropped.
            WhisparrSyncLog.CharacterSetUnknown(log, request.RequestUri?.Host);
            response.Content.Dispose();
            response.Content = new ByteArrayContent([]);
        }

        return response;
    }
}
