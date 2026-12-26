using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

internal sealed record AddDefaultsResolution(AddDefaults? Defaults, MonitorRefusalKind Refusal)
{
    internal static AddDefaultsResolution Refused(MonitorRefusalKind refusal) => new(null, refusal);

    internal static AddDefaultsResolution At(AddDefaults defaults)
        => new(defaults, MonitorRefusalKind.None);
}

// An empty or unreadable list of either refuses before anything is sent. The instance refuses an
// add naming quality profile id zero, and a fresh instance declares no library root to name.
internal static class AddDefaultsProjector
{
    /// <summary>
    /// The declared root a file under <paramref name="instanceFolder"/> can be linked into.
    /// </summary>
    /// <remarks>
    /// The root sharing the longest leading path with the folder. A hard link cannot cross a
    /// filesystem, and on an instance reaching several of the library's volumes each is mounted
    /// under its own leading segment, so the root sharing that segment is the one on the same
    /// filesystem. A root sharing nothing answers null, and a caller registers nothing there rather
    /// than registering where a link would copy the file instead.
    /// </remarks>
    internal static string? RootReachingFrom(
        string instanceFolder, IReadOnlyList<string> instanceRoots)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceFolder);
        ArgumentNullException.ThrowIfNull(instanceRoots);

        string? nearest = null;
        var shared = 0;
        foreach (var root in instanceRoots)
        {
            var common = SharedSegments(instanceFolder, root);
            if (common > shared)
            {
                shared = common;
                nearest = root;
            }
        }

        return shared == 0 ? null : nearest;
    }

    // Leading path segments the two have in common, compared the way the instance spells its own
    // filesystem.
    private static int SharedSegments(string folder, string root)
    {
        var left = PathCandidateGuard.Normalize(folder)
            .Split('/', StringSplitOptions.RemoveEmptyEntries);
        var right = PathCandidateGuard.Normalize(root)
            .Split('/', StringSplitOptions.RemoveEmptyEntries);

        var shared = 0;
        while (shared < left.Length
            && shared < right.Length
            && string.Equals(left[shared], right[shared], StringComparison.OrdinalIgnoreCase))
        {
            shared++;
        }

        return shared;
    }

    internal static AddDefaultsResolution From(string? qualityProfiles, string? rootFolders)
    {
        if (AddChoiceProjector.DefaultQualityProfileIn(qualityProfiles) is not { } profile)
        {
            return AddDefaultsResolution.Refused(MonitorRefusalKind.NoQualityProfile);
        }

        return AddChoiceProjector.DefaultRootFolderIn(rootFolders) is { } rootFolder
            ? AddDefaultsResolution.At(new AddDefaults(profile.Id, rootFolder))
            : AddDefaultsResolution.Refused(MonitorRefusalKind.NoRootFolder);
    }
}
