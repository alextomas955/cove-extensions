using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Jobs;
using WhisparrSync.Linking;
using WhisparrSync.Whisparr;

using CoreJobProgress = Cove.Core.Interfaces.IJobProgress;

namespace WhisparrSync.Syncing;

/// <summary>
/// What one sync acts on. <c>RootOrder</c> holds Cove's library paths, those Whisparr reaches
/// first.
/// </summary>
internal sealed record SyncLibraryAim(
    LinkTarget Target, AddDefaults RunWide, bool AlsoMonitor, IReadOnlyList<string> RootOrder);

/// <summary>
/// Reads what a sync needs before its first scene, when the job starts, because the user can change
/// each of these while it is queued. A sync that lacks one of them fails with the reason.
/// </summary>
internal sealed class SyncLibraryAiming(
    WhisparrTargets targets, LinkAiming linking, FolderAddressPort addressing, AddDefaultsResolver adds)
{
    internal async Task<SyncLibraryAim> AimAsync(
        bool alsoMonitor, string? checkedAddress, CoreJobProgress progress, CancellationToken ct)
    {
        if (await targets.ResolveForRunAsync(checkedAddress, ct).ConfigureAwait(false) is not { } whisparr)
        {
            throw RunReport.NothingAdded(RefusalKind.NotConfigured, progress);
        }

        if (whisparr.Source is not { } source)
        {
            throw RunReport.NothingAdded(whisparr.SourceRefusal, progress);
        }

        var target = linking.At(whisparr, source);

        var roots = await addressing
            .AgreedRootsAsync(whisparr.Instance, target.CoveRoots, ct).ConfigureAwait(false);

        var (adding, _) = await adds.ReadRunWideAsync(whisparr, ct).ConfigureAwait(false);
        return adding.Value is { } runWide
            ? new SyncLibraryAim(
                target,
                runWide,
                alsoMonitor,
                [.. roots.OrderBy(root => root.InstancePath is null).Select(root => root.CoveRoot)])
            : throw RunReport.NothingAdded(adding.Refusal, progress);
    }
}
