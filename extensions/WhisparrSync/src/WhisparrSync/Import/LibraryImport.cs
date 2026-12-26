namespace WhisparrSync.Import;

/// <summary>How one call to the host's own import ended.</summary>
/// <remarks>
/// An import the container could not produce and a file the host refused are separate states. Only
/// one of the two is something a user can act on.
/// </remarks>
internal enum LibraryImportOutcome
{
    /// <summary>The host took the file and the library holds it.</summary>
    Registered,

    /// <summary>The host's import could not be obtained from this extension's container.</summary>
    ServiceUnavailable,

    /// <summary>The host was asked to take a verified file and would not.</summary>
    HostRefused,
}

/// <summary>What one call to the host's own import produced.</summary>
/// <remarks>
/// The video key is null when the call registered nothing.
/// <para>
/// <c>FileId</c> is the row the call attached to the item, and <c>HeldBefore</c> is the rows the item
/// held before the call. The host announces the import before the call returns, so another extension
/// can have renamed the new file already. A row's key does not change then, and its path does.
/// </para>
/// </remarks>
internal sealed record LibraryImport(LibraryImportOutcome Outcome, int? VideoId)
{
    public int? FileId { get; init; }

    public IReadOnlyList<int> HeldBefore { get; init; } = [];
}
