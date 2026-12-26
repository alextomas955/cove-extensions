using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Whisparr;
using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Library;

/// <summary>What one sync acts on: the Whisparr, the values of an add, and the order of the walk.</summary>
/// <remarks>
/// <c>RootOrder</c> holds Cove's library paths, those Whisparr reaches first. <c>OutOfReach</c> holds the
/// others.
/// </remarks>
internal sealed record SyncLibraryAim(
    LinkTarget Target,
    AddDefaults RunWide,
    bool AlsoMonitor,
    IReadOnlyList<string> RootOrder,
    IReadOnlyList<string> OutOfReach);

/// <summary>Reads what a sync needs before its first scene.</summary>
/// <remarks>
/// Read when the job starts, because a person can change each of these while it is queued. A sync that
/// lacks one of them offers no scene, so it fails with the reason.
/// </remarks>
internal sealed class SyncLibraryAiming(
    WhisparrTargets targets, LinkAiming linking, FolderAddressPort addressing)
{
    internal async Task<SyncLibraryAim> AimAsync(
        bool alsoMonitor, string? checkedAddress, CoreJobProgress progress, CancellationToken ct)
    {
        if (await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is not { } whisparr)
        {
            throw RunReport.NothingAdded(MonitorRefusalKind.NotConfigured, progress);
        }

        if (whisparr.Source is not { } source)
        {
            throw RunReport.NothingAdded(whisparr.SourceRefusal, progress);
        }

        var target = linking.At(whisparr, source);

        // One question for each library path. Where Whisparr does not reach one, the answer is the same for
        // every folder in it, so those are not asked about again.
        var reachable = new List<string>();
        var outOfReach = new List<string>();
        foreach (var root in target.CoveRoots)
        {
            var addressed = await addressing.AgreedRootAsync(whisparr.Instance, root, ct).ConfigureAwait(false);
            (addressed.InstancePath is null ? outOfReach : reachable).Add(root);
        }

        var (adding, _) = await AddDefaultsResolver.ReadRunWideAsync(whisparr, ct).ConfigureAwait(false);
        return adding.Value is { } runWide
            ? new SyncLibraryAim(target, runWide, alsoMonitor, [.. reachable, .. outOfReach], outOfReach)
            : throw RunReport.NothingAdded(adding.Refusal, progress);
    }
}
