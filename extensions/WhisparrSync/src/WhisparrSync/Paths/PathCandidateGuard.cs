namespace WhisparrSync.Paths;

internal enum PathCandidateRefusal
{
    /// <summary>Whisparr declares no root folder to take a tail below.</summary>
    NoReportedRoots,

    PathOutsideEveryReportedRoot,

    /// <summary>Cove declares no library root to build a candidate under.</summary>
    NoLibraryRoots,

    /// <summary>Every candidate left the root it was built under.</summary>
    EveryCandidateEscapedItsRoot,
}

/// <summary>
/// The reporting roots are those that contain the reported path, in the order given. Candidates are
/// de-duplicated, in the order they were formed, and empty beside a refusal.
/// </summary>
internal sealed record PathCandidateReading(
    IReadOnlyList<string> ReportingRoots,
    IReadOnlyList<string> Candidates,
    PathCandidateRefusal? Refusal)
{
    /// <summary>
    /// Blank when no reporting root contains the path. Only groups a count, and never decides which
    /// file to import.
    /// </summary>
    public string RefusalRoot => ReportingRoots.Count > 0 ? ReportingRoots[0] : "";
}

internal sealed record ProbedCandidate(string Path, ProbedPath Probed);

/// <summary>
/// Builds the paths one file might be at under another system's roots. Performs no I/O. Inbound it
/// goes from Whisparr's roots to Cove's, and outbound from one Cove root to Whisparr's.
/// </summary>
/// <remarks>
/// A reported path is never passed on, only a path built here under a library root. Cove's import
/// creates a folder row from any directory it is given and checks no library root.
/// <para>
/// Each candidate is canonicalized and only then checked for containment, because a
/// parent-directory segment in the reported tail collapses in that step.
/// </para>
/// <para>
/// Where roots nest, each one that contains the path gives its own candidates. What is on disk
/// settles which file is meant.
/// </para>
/// </remarks>
internal static class PathCandidateGuard
{
    public static PathCandidateReading Read(
        string path,
        IReadOnlyList<string> strippedUnder,
        IReadOnlyList<string> rebuiltUnder)
    {
        var reporting = Usable(strippedUnder);
        if (reporting.Count == 0)
        {
            return Refused(PathCandidateRefusal.NoReportedRoots);
        }

        var containing = reporting
            .Where(root => PathText.TailBelow(path, root) is not null)
            .ToList();
        var tails = containing
            .Select(root => PathText.TailBelow(path, root))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (tails.Count == 0)
        {
            return Refused(PathCandidateRefusal.PathOutsideEveryReportedRoot);
        }

        var hosting = Usable(rebuiltUnder);
        if (hosting.Count == 0)
        {
            return new PathCandidateReading(containing, [], PathCandidateRefusal.NoLibraryRoots);
        }

        var candidates = hosting
            .SelectMany(root => tails.Select(tail => PathText.CandidateUnder(root, tail)))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return candidates.Count == 0
            ? new PathCandidateReading(
                containing, [], PathCandidateRefusal.EveryCandidateEscapedItsRoot)
            : new PathCandidateReading(containing, candidates, null);
    }

    /// <summary>
    /// The candidates that are the file, by presence and size. A null <paramref
    /// name="reportedSize"/> verifies on presence alone.
    /// </summary>
    public static IReadOnlyList<string> Verified(IReadOnlyList<ProbedCandidate> probed, long? reportedSize)
        => [.. probed
            .Where(candidate => candidate.Probed.Exists
                && (reportedSize is null || candidate.Probed.Size == reportedSize))
            .Select(candidate => candidate.Path)];

    private static List<string> Usable(IReadOnlyList<string> roots)
        => [.. roots.Where(root => !string.IsNullOrWhiteSpace(root))];

    private static PathCandidateReading Refused(PathCandidateRefusal refusal)
        => new([], [], refusal);
}
