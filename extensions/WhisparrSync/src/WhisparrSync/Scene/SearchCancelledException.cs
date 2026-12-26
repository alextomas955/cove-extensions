namespace WhisparrSync.Scene;

/// <summary>A stop that came once a search command was sent, so Whisparr can have it.</summary>
internal sealed class SearchCancelledException(OperationCanceledException stopped)
    : OperationCanceledException(stopped.Message, stopped, stopped.CancellationToken);
