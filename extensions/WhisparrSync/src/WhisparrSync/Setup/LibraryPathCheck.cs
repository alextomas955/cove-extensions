using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Import;
using WhisparrSync.Linking;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Setup;

/// <summary>What the root folder check established about Cove's library paths.</summary>
/// <remarks>
/// Agreed holds the library paths a root agreed with. Refused holds, for each root that agreed
/// with nothing, the library path that explains why, which the settings page offers a path for.
/// Several is whether the instance declares more than one root, and null where its roots were not
/// read.
/// </remarks>
internal sealed record RootFolderReading(
    IReadOnlyList<string> Agreed, IReadOnlyList<FolderAddressRefusal> Refused, bool? Several);

/// <summary>The two checks about Cove's library paths: what Whisparr's roots agree with, and writing.</summary>
internal sealed class LibraryPathCheck(
    ReportedRootPort instanceRoots,
    ReportedRootCache rootCache,
    FolderAgreementCache agreementCache,
    FolderAddressPort addressing,
    ICoveLibraryPort library,
    ITreeLinkPort links)
{
    // Within the tree, so the host's scan, which the tree's ignore file keeps out, never sees it.
    private const string ProbePrefix = ".setup-probe-";

    // One item per root the instance declares, and the library paths that agreed with one of them.
    // A library path agreeing with no root is not a failure: Cove may hold libraries Whisparr has
    // nothing to do with. The root list and each refused agreement are read again rather than
    // served from the shared readings, so a root fixed in Whisparr shows on the next check.
    internal async Task<RootFolderReading> RootFolderItemsAsync(
        WhisparrBinding binding,
        IWhisparrClient instance,
        List<SetupCheckItem> items,
        CancellationToken ct)
    {
        rootCache.Forget(binding.Instance);
        agreementCache.ForgetRefusals(binding.Instance);
        var declared = await instanceRoots.ReadAsync(ct).ConfigureAwait(false);
        if (declared is null || declared.Count == 0)
        {
            items.Add(SetupCheck.Item(
                SetupCheckKind.RootFolders,
                declared is null
                    ? SetupFailureReason.RootsUnreadable
                    : SetupFailureReason.NoRootFolders));
            return new RootFolderReading([], [], declared is null ? null : false);
        }

        var target = new FolderAddressTarget(binding, instance);
        var readings = new List<AddressedFolder>();
        foreach (var coveRoot in library.ReadLibraryRoots())
        {
            readings.Add(await addressing.AgreedRootAsync(target, coveRoot, ct).ConfigureAwait(false));
        }

        var explaining = new List<AddressedFolder>();
        foreach (var root in declared)
        {
            if (readings.Any(reading => reading.InstancePath is { } spelled
                && PathCandidateGuard.IsAtOrBelow(root, spelled)))
            {
                items.Add(new SetupCheckItem(
                    SetupCheckKind.RootFolders, SetupCheckState.Passed, root, null, null));
                continue;
            }

            var why = ExplainingReading(root, readings);
            if (why is not null && !explaining.Contains(why))
            {
                explaining.Add(why);
            }

            items.Add(new SetupCheckItem(
                SetupCheckKind.RootFolders,
                SetupCheckState.Failed,
                root,
                SetupFailureReason.RootNotInCoveLibrary,
                why?.Refusal));
        }

        return new RootFolderReading(
            [.. readings
                .Where(reading => reading.InstancePath is not null)
                .Select(reading => reading.CoveRoot)],
            [.. explaining.Select(reading => new FolderAddressRefusal(
                reading.CoveRoot, reading.Refusal!.Value, reading.Tried))],
            declared.Count > 1);
    }

    // A library path that asked about a path under the root says why the root agreed with nothing.
    // Failing that, a library path that could ask about nothing at all says why.
    private static AddressedFolder? ExplainingReading(
        string root, IReadOnlyList<AddressedFolder> readings)
    {
        var refused = readings.Where(reading => reading.Refusal is not null).ToList();

        return refused.FirstOrDefault(reading =>
                   reading.Tried.Any(tried => PathCandidateGuard.IsAtOrBelow(tried, root)))
               ?? refused.FirstOrDefault(reading => reading.Tried.Count == 0);
    }

    // The steps a run takes under a library path, each once: the tree root, its ignore file, and a
    // second name for a file in it. The ignore file is the file given the second name, so the check
    // writes no file the run would not, and the probe name is removed whatever the link answered.
    // Each check uses its own probe name, so two checks that run at once do not take each other's.
    internal SetupFailureReason? WritableReason(string coveRoot)
    {
        if (TreePathGuard.TreeRootUnder(coveRoot) is not { } treeRoot
            || TreePathGuard.IgnoreFileIn(treeRoot) is not { } ignoreFile
            || PathCandidateGuard.CandidateUnder(treeRoot, ProbePrefix + Guid.NewGuid().ToString("N"))
                is not { } probe
            || links.EnsureFolder(treeRoot) is FolderEnsured.NotThere
            || !links.WriteIgnore(treeRoot))
        {
            return SetupFailureReason.NotWritable;
        }

        try
        {
            return links.Link(ignoreFile, probe) is LinkOutcome.Linked
                ? null
                : SetupFailureReason.LinkRefused;
        }
        finally
        {
            links.Remove(treeRoot, probe);
        }
    }
}
