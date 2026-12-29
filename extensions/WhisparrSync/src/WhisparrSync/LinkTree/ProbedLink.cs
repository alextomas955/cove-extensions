namespace WhisparrSync.LinkTree;

/// <summary>
/// A file number is unique only within its volume. The pair survives a rename and a move within the
/// volume, and a copy of the file has another pair.
/// </summary>
internal readonly record struct FileIdentity(ulong Volume, ulong Number);

/// <summary>What one path is, read in a single call. Two readings are equal when they are of one
/// file.</summary>
/// <remarks>
/// <c>Names</c> decides whether removing a name destroys the file: the bytes are freed at one.
/// <c>Changed</c> is when the contents were last written.
/// </remarks>
internal sealed record ProbedLink(FileIdentity Identity, int Names, DateTimeOffset Changed)
{
    public bool Equals(ProbedLink? other) => other is not null && Identity == other.Identity;

    public override int GetHashCode() => Identity.GetHashCode();
}

/// <summary>Null where nothing could be read at the path.</summary>
internal delegate ProbedLink? FileIdentitySource(string path);
