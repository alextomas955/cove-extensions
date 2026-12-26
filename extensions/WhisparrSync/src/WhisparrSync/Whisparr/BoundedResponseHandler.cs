using Microsoft.Extensions.Logging;
using WhisparrSync.Diagnostics;

namespace WhisparrSync.Whisparr;

/// <summary>Raised when an answer was longer than this extension will hold in memory.</summary>
/// <remarks>
/// Not an <see cref="HttpRequestException"/>: failure classification reduces that one to a type name
/// a refused connection produces too, so the local bound would read as an instance never reached.
/// </remarks>
internal sealed class AnswerTooLargeException : Exception
{
    private const string Reason = "The answer was longer than this product will read.";

    public AnswerTooLargeException(int statusCode)
        : base(Reason)
        => StatusCode = statusCode;

    /// <summary>The status the instance answered with before the bound was reached.</summary>
    public int StatusCode { get; }
}

// The generated client reads a whole body as text with no bound of its own, so the read bound is
// applied here, before it sees the content. A refused add answers with a full stack trace, so a body
// past the bound is discarded rather than returned.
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
            WhisparrSyncLog.CharacterSetUnknown(log, request.RequestUri!.Host);
            response.Content.Dispose();
            response.Content = new ByteArrayContent([]);
        }

        return response;
    }
}
