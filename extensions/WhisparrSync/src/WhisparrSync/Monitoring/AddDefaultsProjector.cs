using System.Text.Json.Nodes;
using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Paths;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

internal sealed record AddDefaultsResolution(AddDefaults? Defaults, Refusal Refusal)
{
    internal static AddDefaultsResolution Refused(Refusal refusal) => new(null, refusal);

    internal static AddDefaultsResolution At(AddDefaults defaults)
        => new(defaults, MonitorRefusalKind.None);
}

// A root folder as the instance spells it, and whether the instance says it can reach it.
internal sealed record OfferedRootFolder(string Path, bool Available);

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
    /// <para>
    /// Of several roots that share the same length, the one holding the folder is taken, then the
    /// first one the instance can reach.
    /// </para>
    /// </remarks>
    internal static string? RootReachingFrom(
        string instanceFolder, IReadOnlyList<OfferedRootFolder> instanceRoots)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceFolder);
        ArgumentNullException.ThrowIfNull(instanceRoots);

        List<OfferedRootFolder> nearest = [];
        var shared = 1;
        foreach (var root in instanceRoots)
        {
            var common = SharedSegments(instanceFolder, root.Path);
            if (common > shared)
            {
                shared = common;
                nearest.Clear();
            }

            if (common == shared)
            {
                nearest.Add(root);
            }
        }

        return PathText.MostSpecificRoot(instanceFolder, [.. nearest.Select(root => root.Path)])
            ?? FirstAvailable(nearest);
    }

    // Leading path segments the two have in common, compared the way the instance spells its own
    // filesystem.
    private static int SharedSegments(string folder, string root)
    {
        var left = PathText.Normalize(folder)
            .Split('/', StringSplitOptions.RemoveEmptyEntries);
        var right = PathText.Normalize(root)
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

    // A chosen profile the instance no longer has is refused rather than replaced by the first one
    // offered: another profile can download the wrong quality with nothing to show it.
    internal static AddDefaultsResolution From(
        string? qualityProfiles, string? rootFolders, ChosenQualityProfile? chosen)
    {
        if (QualityProfileProjector.DefaultIn(qualityProfiles) is not { } firstProfile)
        {
            return AddDefaultsResolution.Refused(MonitorRefusalKind.NoQualityProfile);
        }

        if (FirstAvailable(RootFoldersIn(rootFolders)) is not { } rootFolder)
        {
            return AddDefaultsResolution.Refused(MonitorRefusalKind.NoRootFolder);
        }

        if (chosen is not null
            && QualityProfileProjector.ProfilesIn(qualityProfiles)?.Any(held => held.Id == chosen.Id) != true)
        {
            return AddDefaultsResolution.Refused(
                new Refusal(MonitorRefusalKind.ChosenQualityProfileGone, chosen.Name));
        }

        return AddDefaultsResolution.At(new AddDefaults(chosen?.Id ?? firstProfile.Id, rootFolder));
    }

    // In the order the instance lists them. One it says nothing about counts as available.
    internal static IReadOnlyList<OfferedRootFolder> RootFoldersIn(string? body)
        => [.. (WhisparrPayloadReader.ArrayIn(body) ?? [])
            .OfType<JsonObject>()
            .Select(row => new OfferedRootFolder(
                WhisparrPayloadReader.Text(row, "path") ?? string.Empty,
                WhisparrPayloadReader.Flag(row, "accessible") is not false))
            .Where(offered => !string.IsNullOrWhiteSpace(offered.Path))];

    // What an add names where no file decides between these root folders. One the instance cannot reach
    // is named only where it reaches none of them.
    internal static string? FirstAvailable(IEnumerable<OfferedRootFolder> rootFolders)
        => rootFolders.OrderByDescending(offered => offered.Available).FirstOrDefault()?.Path;
}
