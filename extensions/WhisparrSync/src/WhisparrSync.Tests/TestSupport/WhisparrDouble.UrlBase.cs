namespace WhisparrSync.Tests.TestSupport;

// Behind a reverse proxy, which serves Whisparr below a path.
internal sealed partial class WhisparrDouble
{
    public void AnswersBelowAnyPath()
        => Answering = sent => sent.Address.AbsolutePath.IndexOf(ApiPrefix, StringComparison.Ordinal) is > 0 and var at
            ? Answer(new SentRequest(
                sent.Method,
                new Uri(Address + sent.Address.PathAndQuery[at..]),
                sent.Body,
                sent.ApiKey,
                sent.UserAgent))
            : null;
}
