using System.Net;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

// Answers that are not the instance's own, each scripted through Answering.
internal sealed partial class WhisparrDouble
{
    /// <summary>An answer that says Whisparr failed at the request.</summary>
    public static HttpResponseMessage Error() => Json(HttpStatusCode.InternalServerError, "{}");

    /// <summary>A connection that is lost before any answer.</summary>
    public static HttpResponseMessage Lost() => throw new HttpRequestException("The connection was lost.");

    /// <summary>An answer longer than this product reads.</summary>
    public static HttpResponseMessage TooLong(HttpStatusCode status = HttpStatusCode.OK)
        => Json(status, $"\"{new string('o', (int)WhisparrTransport.MaxResponseBytes)}\"");

    /// <summary>An answer that names a character set the framework does not know.</summary>
    public static HttpResponseMessage InAnUnknownCharacterSet(HttpStatusCode status = HttpStatusCode.OK)
    {
        var answer = Json(status, "{}");
        answer.Content.Headers.ContentType!.CharSet = "no-such-set";
        return answer;
    }

    /// <summary>Loses the connection to each request on <paramref name="route"/> before it is worked on.</summary>
    public void LosesTheConnectionOn(HttpMethod method, string route)
        => Answering = sent => sent.Is(method, route) ? Lost() : null;

    /// <summary>
    /// Answers each read of <paramref name="route"/> that follows a write with what
    /// <paramref name="answer"/> gives.
    /// </summary>
    public void AnswersAfterAWrite(string route, Func<HttpResponseMessage?> answer)
        => Answering = sent => sent.Is(HttpMethod.Get, route) && Writes.Count > 0 ? answer() : null;

    /// <summary>Answers with what <paramref name="answer"/> gives once a setup check has read all it reads.</summary>
    public void AnswersAfterTheChecks(Func<SentRequest, HttpResponseMessage?> answer)
    {
        var checkedAll = false;
        Answering = sent =>
        {
            checkedAll |= IsLastOfTheChecks(sent);
            return checkedAll ? answer(sent) : null;
        };
    }

    /// <summary>Awaits <paramref name="act"/> as a setup check sends its last request.</summary>
    public void AtTheEndOfTheChecks(Func<Task> act)
        => Arriving = sent => IsLastOfTheChecks(sent) ? act() : Task.CompletedTask;

    private static bool IsLastOfTheChecks(SentRequest sent) => sent.Is(HttpMethod.Get, "config/host");
}
