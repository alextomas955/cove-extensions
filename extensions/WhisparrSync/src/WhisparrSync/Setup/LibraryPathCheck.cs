using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Paths;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Setup;

/// <summary>What the root folder check established about Cove's library paths.</summary>
/// <remarks>
/// Agreed holds the library paths a Whisparr root agreed with. Refused holds the library paths that can be
/// one of the roots that agreed with nothing, which the settings page offers a path for. It is null where
/// the roots could not be read.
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
    LibraryRoots libraryRoots)
{
    // A library path agreeing with no root is not a failure: Cove may hold libraries Whisparr has
    // nothing to do with. The same is true of a root beside one that agrees, so that only warns, and nothing
    // is added to it. Where no root agrees, one that only awaits a first video warns too, because a download
    // can bring it.
    //
    // The roots and each refused agreement are read again and not taken from the shared readings, so a root
    // fixed in Whisparr shows on the next check.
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
        var matches = RootFolderMatch.Of(declared, readings);
        var isOneHeld = matches.Any(match => match.IsHeld);

        return new RootFolderReading(
            [.. matches.Select(match => ItemFor(match, isOneHeld))],
            [.. readings
                .Where(reading => reading.InstancePath is not null)
                .Select(reading => reading.CoveRoot)],
            [.. matches.SelectMany(match => match.Possible).Distinct()]);

        static SetupCheckItem ItemFor(RootFolderMatch match, bool isOneHeld)
        {
            var root = match.RootFolder.Path;
            if (match.IsHeld)
            {
                return new SetupCheckItem(SetupCheckKind.RootFolders, SetupCheckState.Passed, root, null, null);
            }

            return new SetupCheckItem(
                SetupCheckKind.RootFolders,
                isOneHeld || match.AwaitsAFirstVideo ? SetupCheckState.Warning : SetupCheckState.Failed,
                root,
                SetupFailureReason.RootNotInCoveLibrary,
                match.Possible is [var first, ..] ? first.Refusal : null);
        }

        static RootFolderReading Failing(
            SetupFailureReason reason, IReadOnlyList<FolderAddressRefusal>? refused)
            => new([SetupCheck.Item(SetupCheckKind.RootFolders, reason)], [], refused);
    }
}
