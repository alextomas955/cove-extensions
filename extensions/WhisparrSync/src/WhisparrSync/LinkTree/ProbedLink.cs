namespace WhisparrSync.LinkTree;

/// <summary>What the host's filesystem calls one file: the volume it is on and its number there.</summary>
/// <remarks>
/// Neither half identifies a file alone, because a file number is unique only within its volume.
/// The pair survives a rename and a move within the volume, and a copy of a file carries a
/// different pair, so it is what two systems holding the same bytes under different names pair on.
/// </remarks>
internal readonly record struct FileIdentity(ulong Volume, ulong Number);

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
