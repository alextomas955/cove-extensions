using WhisparrSync.Contracts;
using WhisparrSync.Paths;

namespace WhisparrSync.Import;

/// <summary>Why a reported path produced no candidate to probe.</summary>
public enum PathCandidateRefusal
{
    /// <summary>The delivery named no path.</summary>
    NoReportedPath,

    /// <summary>The reporting instance declares no root folder to take a tail below.</summary>
    NoReportedRoots,

    /// <summary>The reported path lies under none of the roots the instance declares.</summary>
    PathOutsideEveryReportedRoot,

    /// <summary>The host declares no library root to build a candidate under.</summary>
    NoLibraryRoots,

    /// <summary>Every candidate the tails produced left the root it was built under.</summary>
    EveryCandidateEscapedItsRoot,
}

/// <summary>What a reported path and the two systems' library roots make of each other.</summary>
/// <remarks>
/// The reporting roots are those containing the reported path, in the order the instance gave them.
/// The candidates are the part of the path below each of them placed under every host library root,
/// de-duplicated and in the order they were formed. Candidates are empty beside a non-null refusal.
/// </remarks>
public sealed record PathCandidateReading(
    IReadOnlyList<string> ReportingRoots,
    IReadOnlyList<string> Candidates,
    PathCandidateRefusal? Refusal)
{
    /// <summary>The reporting root a refusal from this reading is counted under.</summary>
    /// <remarks>
    /// Blank when no reporting root contains the reported path. Where several reporting roots nest,
    /// the first the instance listed carries the line. This groups a count and never decides which
    /// file to import.
    /// </remarks>
    public string RefusalRoot => ReportingRoots.Count > 0 ? ReportingRoots[0] : "";
}

/// <summary>
/// One candidate path, as <see cref="PathCandidateGuard"/> constructed it, and what a probe found
/// there.
/// </summary>
public sealed record ProbedCandidate(string Path, ProbedPath Probed);

/// <summary>The one path to import, or why there is none.</summary>
/// <remarks>
/// Exactly one of the two members is set, and nothing outside <see cref="PathCandidateGuard"/> can
/// construct a reading in which that is false.
/// </remarks>
public sealed record PathResolution
{
    private PathResolution(string? path, ImportRefusalCause? cause)
    {
        Path = path;
        Cause = cause;
    }

    /// <summary>The path to import, or null when <see cref="Cause"/> says why there is none.</summary>
    public string? Path { get; }

    /// <summary>Why nothing is to be imported, or null when <see cref="Path"/> names what is.</summary>
    public ImportRefusalCause? Cause { get; }

    internal static PathResolution Import(string path) => new(path, null);

    internal static PathResolution Refuse(ImportRefusalCause cause) => new(null, cause);
}

/// <summary>
/// Builds the absolute paths one file might really be at, under another system's own library roots.
/// </summary>
/// <remarks>
/// The arithmetic is direction-neutral. Inbound it is called with the reporting instance's roots to
/// strip under and the host's library roots to rebuild under; outbound those two are swapped, with
/// a single library root to strip under so exactly one tail is produced.
/// <para>
/// Pure, and performs no I/O. Whether a candidate is really that file is a separate reading, taken
/// through <see cref="ImportPathPort"/> inbound and through the instance outbound.
/// </para>
/// <para>
/// The path handed onward is always one this class constructed by joining a tail under a host
/// library root. The string the delivery reported is never passed through, because the host's own
/// import creates a folder row from whatever directory it is handed without consulting a library
/// root.
/// </para>
/// <para>
/// Each constructed candidate is canonicalized and then re-checked for containment under the root
/// it was built under. A parent-directory segment in the reported tail collapses during that step,
/// so the check has to come after it.
/// </para>
/// <para>
/// Where several reporting roots nest, every one containing the reported path yields its own tail
/// and its own candidates, and none is chosen here: what is on disk settles which file is meant.
/// </para>
/// <para>
/// Containment under a host library root is a yes-or-no gate and never selects one. The host's
/// import takes an absolute path and no root.
/// </para>
/// </remarks>
public static class PathCandidateGuard
{
    /// <summary>
    /// What <paramref name="path"/> could resolve to: a tail taken below each of
    /// <paramref name="strippedUnder"/> and placed under each of <paramref name="rebuiltUnder"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">Either root list is null.</exception>
    public static PathCandidateReading Read(
        string? path,
        IReadOnlyList<string> strippedUnder,
        IReadOnlyList<string> rebuiltUnder)
    {
        ArgumentNullException.ThrowIfNull(strippedUnder);
        ArgumentNullException.ThrowIfNull(rebuiltUnder);

        if (string.IsNullOrWhiteSpace(path))
        {
            return Refused(PathCandidateRefusal.NoReportedPath);
        }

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

    /// <summary>What the probe results make of the candidates.</summary>
    /// <remarks>
    /// One verified candidate is the file the delivery named; none and more than one are separate
    /// refusals, because a misconfigured root and one absent file are different things to act on.
    /// A null <paramref name="reportedSize"/> verifies on presence alone and is not a mismatch.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="probed"/> is null.</exception>
    public static PathResolution Resolve(IReadOnlyList<ProbedCandidate> probed, long? reportedSize)
    {
        ArgumentNullException.ThrowIfNull(probed);

        var verified = probed
            .Where(candidate => Verifies(candidate, reportedSize))
            .Select(candidate => candidate.Path)
            .ToList();

        return verified.Count switch
        {
            1 => PathResolution.Import(verified[0]),
            0 => PathResolution.Refuse(ImportRefusalCause.NotFoundUnderAnyRoot),
            _ => PathResolution.Refuse(ImportRefusalCause.AmbiguousCandidates),
        };
    }

    // A file of the right name and a different length is a different file. The delivery reports
    // a size, so a reported one is always checked.
    internal static bool Verifies(ProbedCandidate candidate, long? reportedSize)
        => candidate.Probed.Exists
            && (reportedSize is null || candidate.Probed.Size == reportedSize);

    private static List<string> Usable(IReadOnlyList<string> roots)
        => [.. roots.Where(root => !string.IsNullOrWhiteSpace(root))];

    private static PathCandidateReading Refused(PathCandidateRefusal refusal)
        => new([], [], refusal);
}
