namespace WhisparrSync.Linking;

/// <summary>What one path is, read in a single call.</summary>
/// <remarks>
/// Equality is <see cref="Identity"/> alone. Two readings of one file taken at different moments
/// are the same file whatever the other two members say, and a reading of a copy is a different
/// file however closely the two agree.
/// <para>
/// <c>Names</c> is how many names the file has at the moment of the reading. A removal frees the
/// bytes only at one, so it is the member that decides whether removing a name destroys a file.
/// </para>
/// <para>
/// <c>Changed</c> is when the file's contents were last written, which is the one time both
/// platforms report for a file rather than for a name.
/// </para>
/// </remarks>
internal sealed record ProbedLink(FileIdentity Identity, int Names, DateTimeOffset Changed)
{
    /// <inheritdoc/>
    public bool Equals(ProbedLink? other) => other is not null && Identity == other.Identity;

    /// <inheritdoc/>
    public override int GetHashCode() => Identity.GetHashCode();
}
