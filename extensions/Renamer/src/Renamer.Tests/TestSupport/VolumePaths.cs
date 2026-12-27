using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Tests.TestSupport;

// Two volumes are two drive letters on Windows and two mounts elsewhere. The mount table is fixed, because
// the real one depends on the machine.
internal static class VolumePaths
{
    /// <summary><c>C:\dir\name</c> or <c>/c/dir/name</c>.</summary>
    public static string OnVol(string vol, string name) =>
        OperatingSystem.IsWindows() ? $@"{vol}:\dir\{name}" : $"/{vol.ToLowerInvariant()}/dir/{name}";

    // Null on Windows, where a path with a drive letter never needs the table.
    public static readonly IReadOnlyCollection<string>? Mounts =
        OperatingSystem.IsWindows() ? null : ["/", "/c", "/d", "/e"];

    public static string RootOf(string vol) => VolumeClassifier.VolumeKey(OnVol(vol, "x"), Mounts);

    public static readonly int Budget = new RenamerOptions().FullPathMax;

    // "C:\dir\" and "/c/dir/" have the same length, so one length fits both platforms.
    private const int OnVolPrefixLength = 7;

    /// <summary>A name that makes <see cref="OnVol"/> exactly <paramref name="total"/> long.</summary>
    public static string NameForPathLength(int total) =>
        new string('n', total - OnVolPrefixLength - ".mkv".Length) + ".mkv";
}
