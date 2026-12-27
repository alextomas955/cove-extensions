namespace WhisparrSync.Tests.TestSupport;

// An instance behind a reverse proxy, which serves it below a path.
internal sealed partial class WhisparrDouble
{
    /// <summary>Has this instance answer below any path of its address, and not only at the top.</summary>
    public void AnswersBelowAnyPath()
        => Answering = sent => sent.Address.AbsolutePath.IndexOf(ApiPrefix, StringComparison.Ordinal) is > 0 and var at
            ? Answer(new SentRequest(
                sent.Method, new Uri(Address + sent.Address.PathAndQuery[at..]), sent.Body, sent.ApiKey))
            : null;
}
