using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Options;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Monitoring;

internal sealed record AddDefaultsResolution(AddDefaults? Defaults, Refusal Refusal)
{
    internal static AddDefaultsResolution Refused(Refusal refusal) => new(null, refusal);

    internal static AddDefaultsResolution At(AddDefaults defaults)
        => new(defaults, MonitorRefusalKind.None);
}

// An empty or unreadable list of either refuses before anything is sent. The instance refuses an
// add naming quality profile id zero, and a fresh instance declares no library root to name.
internal static class AddDefaultsProjector
{
    /// <summary>
    /// Where a scene whose files are in <paramref name="instanceFolder"/> is registered.
    /// </summary>
    /// <remarks>
    /// The root sharing the longest leading path with the folder. A hard link cannot cross a
    /// filesystem, and on an instance reaching several of the library's volumes each is mounted
    /// under its own leading segment, so the root sharing that segment is the one on the same
    /// filesystem. A root sharing nothing answers null, and a caller registers nothing there rather
    /// than registering where a link would copy the file instead.
    /// <para>
    /// Of several roots that share the same length, the one holding the folder is taken, then the one
    /// <paramref name="runWide"/> names, then the first. A run that adds nothing has no
    /// <paramref name="runWide"/>.
    /// </para>
    /// </remarks>
    internal static EntityPlacement RootReachingFrom(
        string instanceFolder, IReadOnlyList<string> instanceRoots, RunWideAdd? runWide = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceFolder);
        ArgumentNullException.ThrowIfNull(instanceRoots);

        List<string> nearest = [];
        var shared = 1;
        foreach (var root in instanceRoots)
        {
            var common = SharedSegments(instanceFolder, root);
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

        if (nearest.Count == 0)
        {
            return EntityPlacement.Nowhere;
        }

        if (PathCandidateGuard.MostSpecificRoot(instanceFolder, nearest) is { } holding)
        {
            return new EntityPlacement(holding, null);
        }

        return new EntityPlacement(
            nearest.Find(root => root == runWide?.RootFolder) ?? nearest[0], null)
        {
            WantsTheRootFolderThatIsGone = runWide is { RootFolderIsGone: true }
                && SharedSegments(instanceFolder, runWide.RootFolder) >= shared,
        };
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

    // A choice the instance no longer has is refused rather than replaced by the first one offered:
    // another profile can download the wrong quality with nothing to show it.
    internal static RunWideResolution From(
        string? qualityProfiles, string? rootFolders, ChosenAddValues? chosen)
    {
        if (AddChoiceProjector.DefaultQualityProfileIn(qualityProfiles) is not { } firstProfile)
        {
            return RunWideResolution.Refused(MonitorRefusalKind.NoQualityProfile);
        }

        if (AddChoiceProjector.DefaultRootFolderIn(rootFolders) is not { } firstRootFolder)
        {
            return RunWideResolution.Refused(MonitorRefusalKind.NoRootFolder);
        }

        if (chosen?.QualityProfile is { } profile
            && AddChoiceProjector.QualityProfilesIn(qualityProfiles)?.Any(held => held.Id == profile.Id) != true)
        {
            return RunWideResolution.Refused(
                new Refusal(MonitorRefusalKind.ChosenQualityProfileGone, profile.Name));
        }

        var profileId = chosen?.QualityProfile?.Id ?? firstProfile.Id;
        if (chosen?.RootFolder is not { } rootFolder)
        {
            return RunWideResolution.At(new RunWideAdd(profileId, firstRootFolder));
        }

        // The instance's own spelling is the one an add names.
        var held = AddChoiceProjector.RootFoldersIn(rootFolders)?.FirstOrDefault(offered =>
            ImportRootRefusals.NormaliseRoot(offered.Path) == ImportRootRefusals.NormaliseRoot(rootFolder));
        return RunWideResolution.At(
            new RunWideAdd(profileId, held?.Path ?? rootFolder, RootFolderIsGone: held is null));
    }
}
