using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Options;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

// The Whisparr one request or one run acts on. Source is null where Whisparr named no metadata
// source this extension reads, and an action that needs an identity then refuses. SourceRead is the
// read it came from. PageAddress is where the Open in Whisparr links are built. Unanswered counts
// the requests through this target that got no answer.
internal sealed record WhisparrTarget(
    WhisparrInstance Instance,
    WhisparrAnswer<MetadataSource?> SourceRead,
    Uri PageAddress)
{
    internal WhisparrBinding Binding => Instance.Binding;

    internal MetadataSource? Source => SourceRead.Value;

    // The profile the user chose in this Whisparr, as stored when the target was resolved. Null
    // where none was chosen in it.
    internal ChosenQualityProfile? ChosenProfile { get; init; }

    // Whether Cove holds a pause of the downloads now. Whisparr then ends a search as successful and has
    // asked no indexer. Ask just before each search is sent, because a job can run for long and the user
    // can pause meanwhile.
    internal required Func<CancellationToken, Task<bool>> AreDownloadsPausedAsync { get; init; }

    internal UnansweredRequests Unanswered { get; } = new();

    internal required UnsettledSceneWrites Unsettled { get; init; }

    // How long the presses through this target can still wait for a refresh that Whisparr runs by itself.
    // A run over a selection shares it, so it does not wait for the whole read of a studio.
    internal TimeSpan PressWaitLeft { get; set; } = TimeSpan.FromSeconds(30);

    internal RefusalKind SourceRefusal
        => SourceRead.Taken ? RefusalKind.MetadataSourceNotRead : Refusal.OfRead(SourceRead);

    internal async Task<Resolved<string>> IdentityOfAsync(
        EntityIdentityPort identities, WhisparrEntityKind kind, int coveId, CancellationToken ct)
        => Source is { } source
            ? await identities.ResolveAsync(kind, coveId, source, ct).ConfigureAwait(false)
            : SourceRefusal;

    internal TAnswer Counted<TAnswer>(TAnswer answer)
        where TAnswer : WhisparrAnswer
    {
        if (answer.Outcome is WhisparrOutcome.NoAnswer)
        {
            Unanswered.NotAnswered();
        }
        else
        {
            Unanswered.Answered();
        }

        return answer;
    }

    // For a list of what Whisparr holds or excludes. One it refused, or that cannot be read, stops
    // a run as one that did not arrive does.
    internal WhisparrAnswer<T> CountedWhereRead<T>(WhisparrAnswer<T> answer)
    {
        if (answer.Value is null)
        {
            Unanswered.NotAnswered();
        }
        else
        {
            Unanswered.Answered();
        }

        return answer;
    }
}

/// <summary>
/// How many requests in a row got no answer. One can be a dropped connection. Several are a
/// Whisparr that stopped or is restarting, and a run that went on would count each item it has left
/// as failed.
/// </summary>
internal sealed class UnansweredRequests
{
    private const int StoppedAfter = 3;

    private int _inARow;

    private volatile bool _isOver;

    internal void Answered() => Interlocked.Exchange(ref _inARow, 0);

    internal void NotAnswered() => Interlocked.Increment(ref _inARow);

    /// <summary>
    /// For a run that can send nothing more, also where Whisparr answers again. Changes that it holds are not
    /// sent either.
    /// </summary>
    internal WhisparrStoppedAnsweringException Stop()
    {
        _isOver = true;
        return new WhisparrStoppedAnsweringException();
    }

    /// <summary>Call it before each item a run starts.</summary>
    internal void ThrowIfStopped()
    {
        if (_isOver || Volatile.Read(ref _inARow) >= StoppedAfter)
        {
            throw new WhisparrStoppedAnsweringException();
        }
    }
}

internal sealed class WhisparrStoppedAnsweringException() : Exception(Reason)
{
    internal const string Reason =
        "Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run "
            + "this again.";
}
