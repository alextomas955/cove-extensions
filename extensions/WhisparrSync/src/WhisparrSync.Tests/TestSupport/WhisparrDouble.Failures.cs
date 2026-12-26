using System.Net;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

// Answers that are not the instance's own, each scripted through Answering.
internal sealed partial class WhisparrDouble
{
    /// <summary>An answer longer than this product reads.</summary>
    public static HttpResponseMessage TooLong(HttpStatusCode status = HttpStatusCode.OK)
        => Json(status, new string(' ', (int)WhisparrTransport.MaxResponseBytes + 1));

    /// <summary>Loses the connection to each request on <paramref name="route"/> before it is worked on.</summary>
    public void LosesTheConnectionOn(HttpMethod method, string route)
        => Answering = sent => sent.Is(method, route)
            ? throw new HttpRequestException("The connection was lost.")
            : null;

    /// <summary>
    /// Answers each read of <paramref name="route"/> that follows a write with what
    /// <paramref name="answer"/> gives.
    /// </summary>
    public void AnswersAfterAWrite(string route, Func<HttpResponseMessage?> answer)
        => Answering = sent => sent.Is(HttpMethod.Get, route) && Writes.Count > 0 ? answer() : null;
}
