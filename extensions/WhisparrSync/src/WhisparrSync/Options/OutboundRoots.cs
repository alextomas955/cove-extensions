using WhisparrSync.Contracts;
using WhisparrSync.Paths;

namespace WhisparrSync.Options;

/// <summary>
/// One Cove library root that Whisparr established no path for. The paths tried are one per root
/// Whisparr declares plus Cove's own spelling, so they do not grow with the library.
/// </summary>
internal sealed record OutboundRootRefusal
{
    public const int PathsTriedKept = 3;

    private readonly string _root = "";
    private readonly List<string> _pathsTried = [];

    public string Root
    {
        get => _root;
        init => _root = PathText.NormaliseRoot(value);
    }

    public FolderAgreementRefusal Refusal { get; init; }

    /// <summary>
    /// An add or a job needed the root. A setup check that finds nothing needing it does not take
    /// that back.
    /// </summary>
    public bool NeededByARun { get; init; }

    /// <summary>In the order they were formed.</summary>
    public List<string> PathsTried
    {
        get => _pathsTried;
        init => _pathsTried = value.Count <= PathsTriedKept
            ? value
            : [.. value.Take(PathsTriedKept)];
    }
}

/// <summary>
/// The path the user entered for one Cove library root. Only a candidate: the probe decides on the
/// save and on every later run.
/// </summary>
internal sealed record OutboundRootMapping
{
    private readonly string _coveRoot = "";
    private readonly string _instanceRoot = "";

    public string CoveRoot
    {
        get => _coveRoot;
        init => _coveRoot = PathText.NormaliseRoot(value);
    }

    public string InstanceRoot
    {
        get => _instanceRoot;
        init => _instanceRoot = PathText.NormaliseRoot(value);
    }
}
