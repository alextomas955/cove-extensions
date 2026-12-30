using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.LinkTree;
using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Setup;

/// <summary>What the root folder check established about Cove's library paths.</summary>
/// <remarks>
/// Agreed holds the library paths a Whisparr root agreed with. Refused holds, for each root that
/// agreed with nothing, the library path that explains why, which the settings page offers a path
/// for. It is null where the roots could not be read.
/// </remarks>
internal sealed record RootFolderReading(
    IReadOnlyList<SetupCheckItem> Items,
    IReadOnlyList<string> Agreed,
    IReadOnlyList<FolderAddressRefusal>? Refused);

internal sealed class LibraryPathCheck(
    ReportedRootPort instanceRoots,
    ReportedRootCache rootCache,
    FolderAgreementCache agreementCache,
    FolderAddressPort addressing,
    LibraryRoots libraryRoots,
    FileIdentitySource identify,
    FileRefusalLog refusals)
{
    // Within the tree, so Cove's scan, which the tree's ignore file keeps out, never sees it.
    private const string ProbePrefix = ".setup-probe-";

    // A library path agreeing with no root is not a failure: Cove may hold libraries Whisparr has
    // nothing to do with. The roots and each refused agreement are read again and not taken from
    // the shared readings, so a root fixed in Whisparr shows on the next check.
    internal async Task<RootFolderReading> ReadAsync(WhisparrInstance instance, CancellationToken ct)
    {
        rootCache.Forget(instance.Binding.Instance);
        agreementCache.ForgetRefusals(instance.Binding.Instance);
        var declared = await instanceRoots.ReadAsync(instance, ct).ConfigureAwait(false);
        if (declared is null)
        {
            return Failing(SetupFailureReason.RootsUnreadable, refused: null);
        }

        if (declared.Count == 0)
        {
            return Failing(SetupFailureReason.NoRootFolders, refused: []);
        }

        var readings = await addressing.AgreedRootsAsync(instance, libraryRoots.Read(), ct).ConfigureAwait(false);
        var refused = readings
            .Where(reading => reading.Refusal is not null)
            .Select(reading => new FolderAddressRefusal(reading.CoveRoot, reading.Refusal!.Value, reading.Tried))
            .ToList();

        var items = new List<SetupCheckItem>();
        var explaining = new List<FolderAddressRefusal>();
        foreach (var root in declared.Select(offered => offered.Path))
        {
            if (readings.Any(reading => reading.InstancePath is { } spelled
                && PathText.IsAtOrBelow(root, spelled)))
            {
                items.Add(new SetupCheckItem(
                    SetupCheckKind.RootFolders, SetupCheckState.Passed, root, null, null));
                continue;
            }

            var why = Explaining(root, refused);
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
            items,
            [.. readings
                .Where(reading => reading.InstancePath is not null)
                .Select(reading => reading.CoveRoot)],
            explaining);

        static RootFolderReading Failing(
            SetupFailureReason reason, IReadOnlyList<FolderAddressRefusal>? refused)
            => new([SetupCheck.Item(SetupCheckKind.RootFolders, reason)], [], refused);
    }

    // A library path that asked about a path under the root says why the root agreed with nothing.
    // Failing that, a library path that could ask about nothing at all says why.
    private static FolderAddressRefusal? Explaining(string root, IReadOnlyList<FolderAddressRefusal> refused)
        => refused.FirstOrDefault(refusal => refusal.Tried.Any(tried => PathText.IsAtOrBelow(tried, root)))
            ?? refused.FirstOrDefault(refusal => refusal.Tried.Count == 0);

    // The steps a run takes under a library path, each once: the tree root, its ignore file, a
    // second name for a file in it, and the reading that recognizes that name. Each check uses its
    // own probe name, so two checks at once do not take each other's.
    internal SetupFailureReason? WritableReason(string coveRoot)
    {
        if (TreePathGuard.TreeRootUnder(coveRoot) is not { } treeRoot
            || TreePathGuard.IgnoreFileIn(treeRoot) is not { } ignoreFile
            || PathText.CandidateUnder(treeRoot, ProbePrefix + Guid.NewGuid().ToString("N"))
                is not { } probe
            || !TreeLinkPort.WriteIgnore(treeRoot, refusals))
        {
            return SetupFailureReason.NotWritable;
        }

        try
        {
            if (TreeLinkPort.Link(ignoreFile, probe, refusals) is not LinkOutcome.Linked)
            {
                return SetupFailureReason.LinkRefused;
            }

            // Some merged file systems, such as an Unraid user share, give each name of one file its
            // own number. A link there reads as a new download, and is never removed.
            return identify(ignoreFile) is { } file && file.Equals(identify(probe))
                ? null
                : SetupFailureReason.LinkNotRecognized;
        }
        finally
        {
            TreeLinkPort.Remove(treeRoot, probe, refusals);
        }
    }
}
