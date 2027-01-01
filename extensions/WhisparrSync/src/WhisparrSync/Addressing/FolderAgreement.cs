using System.Diagnostics;
using WhisparrSync.Contracts;
using WhisparrSync.Paths;

namespace WhisparrSync.Addressing;

/// <summary>
/// A candidate is one root Whisparr declares followed by the sample file's tail below the Cove
/// root.
/// </summary>
internal sealed record FolderCandidates(
    IReadOnlyList<string> Candidates, FolderAgreementRefusal? Refusal);

/// <summary>
/// <c>InstanceRoot</c> is Whisparr's spelling of the Cove root. <c>Tried</c> lists the candidates
/// in the order they were formed.
/// </summary>
internal sealed record FolderAgreementReading(
    string? InstanceRoot, FolderAgreementRefusal? Refusal, IReadOnlyList<string> Tried)
{
    /// <summary>
    /// Whether a request got no answer at all. False where an answer arrived that could not be
    /// used: the same request gets it again, so there is nothing to wait for.
    /// </summary>
    public bool Unanswered { get; init; }
}

/// <summary>
/// Matches one Cove library root to the roots Whisparr declares. Performs no I/O: the caller asks
/// Whisparr whether a candidate holds the sample file.
/// </summary>
/// <remarks>
/// The root is what is left of the verified candidate without the tail that was appended to it, so
/// nested Whisparr roots need no tie-break.
/// </remarks>
internal static class FolderAgreement
{
    /// <summary>
    /// A path the user entered replaces every other candidate, because asking about the others
    /// would restore the ambiguity it removes. Whisparr's answer still decides.
    /// </summary>
    public static FolderCandidates CandidatesFor(
        string sampleFilePath,
        string coveRoot,
        IReadOnlyList<string> instanceRoots,
        string? mapping)
    {
        var supplied = string.IsNullOrWhiteSpace(mapping) ? null : mapping;

        var reading = PathCandidateGuard.Read(
            sampleFilePath, [coveRoot], supplied is null ? instanceRoots : [supplied]);
        if (reading.Refusal is { } refused)
        {
            return new FolderCandidates([], ReasonFor(refused));
        }

        if (supplied is not null)
        {
            return new FolderCandidates(reading.Candidates, null);
        }

        // Cove's own spelling is a candidate too. Where both systems use one path, or Whisparr's
        // root is below the Cove root, no rebuilt candidate names the file. It goes last, so that a
        // run that reports one of the paths it tried reports one Whisparr could hold. On Windows the two
        // can differ in case alone, and both would then name the one file.
        var asTheLibrarySpellsIt = PathText.Normalize(sampleFilePath);

        return new FolderCandidates(
            reading.Candidates.Any(candidate => PathText.IsSame(candidate, asTheLibrarySpellsIt))
                ? reading.Candidates
                : [.. reading.Candidates, asTheLibrarySpellsIt],
            null);
    }

    /// <summary>
    /// The folders of <paramref name="coveRoot"/>, as Cove spells them, that Whisparr has as root folders where
    /// it spells the library root as the user entered it, or as Cove does.
    /// </summary>
    public static IReadOnlyList<string> InstanceRootsInside(
        string coveRoot, IReadOnlyList<string> coveRoots, string? mapping, IReadOnlyList<string> instanceRoots)
    {
        var spelled = string.IsNullOrWhiteSpace(mapping) ? coveRoot : mapping;
        return [.. instanceRoots
            .Select(root => PathText.TailBelow(root, spelled) is { } tail ? PathText.CandidateUnder(coveRoot, tail) : null)
            .OfType<string>()
            .Where(folder => PathText.MostSpecificRoot(folder, coveRoots) == coveRoot)];
    }

    public static FolderAgreementReading Resolve(
        string sampleFilePath,
        string coveRoot,
        IReadOnlyList<ProbedCandidate> probed,
        long sampleSize)
    {
        var tried = probed.Select(candidate => candidate.Path).ToList();
        var verified = PathCandidateGuard.Verified(probed, sampleSize);

        if (verified.Count > 1)
        {
            return new FolderAgreementReading(
                null, FolderAgreementRefusal.MoreThanOneResolved, tried);
        }

        var tail = PathText.TailBelow(sampleFilePath, coveRoot);
        var agreed = verified.Count == 1 && tail is not null
            ? RootOf(verified[0], tail)
            : null;

        return agreed is null
            ? new FolderAgreementReading(null, FolderAgreementRefusal.NothingResolved, tried)
            : new FolderAgreementReading(agreed, null, tried);
    }

    /// <summary>
    /// Null when <paramref name="folder"/> is not under <paramref name="coveRoot"/>.
    /// </summary>
    public static string? Address(string folder, string coveRoot, string instanceRoot)
    {
        if (!PathText.IsAtOrBelow(folder, coveRoot))
        {
            return null;
        }

        // The folder is the root itself, which can hold files too.
        var addressed = PathText.TailBelow(folder, coveRoot) is { } tail
            ? PathText.CandidateUnder(instanceRoot, tail)
            : PathText.Normalize(instanceRoot).TrimEnd('/');
        return addressed is null ? null : AsTheInstanceSpells(addressed);
    }

    // Whisparr on Windows refuses a drive path or a network share spelled with forward slashes, and
    // a bare drive with no separator after it. Two leading slashes name a share.
    internal static string AsTheInstanceSpells(string path)
    {
        if (path.StartsWith("//", StringComparison.Ordinal))
        {
            return path.Replace('/', '\\');
        }

        if (path is not [var drive, ':', ..] || !char.IsAsciiLetter(drive))
        {
            return path;
        }

        return path.Length == 2 ? path + '\\' : path.Replace('/', '\\');
    }

    // Null where the candidate does not end in the tail, which happens when the containment check
    // collapsed a parent segment.
    private static string? RootOf(string candidate, string tail)
    {
        var suffix = "/" + PathText.Normalize(tail).TrimStart('/');
        return candidate.EndsWith(suffix, StringComparison.Ordinal)
            ? AsTheInstanceSpells(candidate[..^suffix.Length])
            : null;
    }

    // Outbound the two root lists are swapped, so the reported path here is the sample file and the
    // library roots are Whisparr's.
    private static FolderAgreementRefusal ReasonFor(PathCandidateRefusal refusal)
        => refusal switch
        {
            PathCandidateRefusal.NoLibraryRoots => FolderAgreementRefusal.InstanceDeclaresNoRoot,
            PathCandidateRefusal.EveryCandidateEscapedItsRoot
                => FolderAgreementRefusal.NothingResolved,
            PathCandidateRefusal.NoReportedRoots
                or PathCandidateRefusal.PathOutsideEveryReportedRoot
                => FolderAgreementRefusal.NoFileToProbeWith,
            _ => throw new UnreachableException(),
        };
}
