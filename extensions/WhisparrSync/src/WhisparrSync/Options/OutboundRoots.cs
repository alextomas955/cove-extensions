using WhisparrSync.Contracts;
using WhisparrSync.Paths;

namespace WhisparrSync.Options;

/// <summary>One Cove library root the connected instance established no path for.</summary>
/// <remarks>
/// <see cref="PathsTried"/> holds at most <see cref="PathsTriedKept"/> entries. That is a fixed-size
/// design, not a cap on something that grows: the paths asked about under one root are one per root
/// the instance declares plus the library's own spelling, and the folders under the root do not enter
/// into it.
/// <para>
/// <see cref="Root"/> is normalised on the way in, so two spellings of one root differing only by a
/// trailing separator are one entry rather than two.
/// </para>
/// </remarks>
internal sealed record OutboundRootRefusal
{
    /// <summary>How many of the paths asked about one root's entry holds.</summary>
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
    /// An add or a job needed the root. A setup check that finds nothing needing it does not take that back.
    /// </summary>
    public bool NeededByARun { get; init; }

    /// <summary>The paths the instance was asked about, in the order they were formed.</summary>
    public List<string> PathsTried
    {
        get => _pathsTried;
        init => _pathsTried = value.Count <= PathsTriedKept
            ? value
            : [.. value.Take(PathsTriedKept)];
    }
}

/// <summary>Where an operator states one Cove library root is on the connected instance.</summary>
/// <remarks>
/// A candidate rather than a fact: the probe decides on the save and on every later run alike, so a
/// mapping stored here is never a path anything is handed on trust.
/// <para>
/// Both roots are normalised on the way in, so a path typed with a trailing separator keys and
/// rebuilds the same way one typed without it does.
/// </para>
/// </remarks>
internal sealed record OutboundRootMapping
{
    private readonly string _coveRoot = "";
    private readonly string _instanceRoot = "";

    public string CoveRoot
    {
        get => _coveRoot;
        init => _coveRoot = PathText.NormaliseRoot(value);
    }

    /// <summary>Where the instance holds that root, as the operator stated it.</summary>
    public string InstanceRoot
    {
        get => _instanceRoot;
        init => _instanceRoot = PathText.NormaliseRoot(value);
    }
}
