using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Import;
using WhisparrSync.Linking;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Renaming;

namespace WhisparrSync.Tests.TestSupport;

// The import core over a case's own doubles. A part the case does not name gets a fresh instance
// that nothing else reads.
internal static class ImportCores
{
    // A null root is an instance that declares no root folder.
    public static ImportCore Over(
        string? root,
        ICoveLibraryPort library,
        IImportPathPort paths,
        FakeStore store,
        ITreeLinkPort? links = null,
        OptionsWriteGate? gate = null,
        FollowUpScanCoalescer? followUp = null,
        ProviderEndpointPort? providers = null,
        ILogger? log = null,
        RenamerFollowUp? renamer = null)
        => new(
            root is null ? InstanceRoots.Of() : InstanceRoots.Of(root),
            library,
            new ImportFilesystem(paths, links ?? new RecordingTreeLinkPort()),
            new OptionsWriting(
                new OptionsStore(store, NullLogger.Instance),
                gate ?? new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance)),
            FollowingUp(followUp ?? new FollowUpScanCoalescer(TimeProvider.System, NullLogger<FollowUpScanCoalescer>.Instance), renamer),
            providers ?? TestProviderCatalogues.EverySource(),
            log ?? NullLogger.Instance);

    // Lists no performer, and runs without Renamer where a case names none.
    public static ImportFollowUp FollowingUp(FollowUpScanCoalescer scan, RenamerFollowUp? renamer = null)
        => new(
            scan,
            new ArrivedScenes((_, _) => Task.CompletedTask),
            renamer ?? new RenamerFollowUp(RenamerHost.WithoutRenamer().Presence, _ => { }, _ => Task.CompletedTask));
}
