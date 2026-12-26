namespace WhisparrSync.Whisparr;

/// <summary>How many requests in a row one connection sent that Whisparr gave no answer to.</summary>
/// <remarks>
/// One request with no answer can be a dropped connection. Several in a row with no answer between
/// them is an instance that has stopped or is restarting, and a run that went on would send every
/// item it has left to it and count each as failed. A run checks this before each item it starts.
/// </remarks>
internal sealed class UnansweredRequests
{
    private const int StoppedAfter = 3;

    private int _inARow;

    internal void Answered() => Interlocked.Exchange(ref _inARow, 0);

    internal void NotAnswered() => Interlocked.Increment(ref _inARow);

    /// <exception cref="WhisparrStoppedAnsweringException">
    /// The last requests in a row had no answer.
    /// </exception>
    internal void ThrowIfStopped()
    {
        if (Volatile.Read(ref _inARow) >= StoppedAfter)
        {
            throw new WhisparrStoppedAnsweringException();
        }
    }
}
