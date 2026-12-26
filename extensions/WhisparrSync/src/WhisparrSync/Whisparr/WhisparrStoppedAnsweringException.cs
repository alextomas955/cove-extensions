namespace WhisparrSync.Whisparr;

/// <summary>Whisparr gave no answer to several requests in a row, so a run sent it nothing more.</summary>
internal sealed class WhisparrStoppedAnsweringException() : Exception(Reason)
{
    internal const string Reason =
        "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run "
            + "this again.";
}
