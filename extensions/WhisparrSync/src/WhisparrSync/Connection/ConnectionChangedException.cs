namespace WhisparrSync.Connection;

/// <summary>
/// The stored connection names another Whisparr than the one the setup checks passed for.
/// </summary>
internal sealed class ConnectionChangedException() : Exception(Reason)
{
    internal const string Reason =
        "The Whisparr address changed after its setup checks passed, so nothing more was sent to "
            + "Whisparr. Try again.";
}
