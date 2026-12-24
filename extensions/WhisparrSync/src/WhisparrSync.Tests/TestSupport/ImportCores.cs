using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Import;
using WhisparrSync.Linking;
using WhisparrSync.Options;
using WhisparrSync.Providers;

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
        ILogger? log = null)
        => new(
            root is null ? InstanceRoots.Of() : InstanceRoots.Of(root),
            library,
            new ImportFilesystem(paths, links ?? new RecordingTreeLinkPort()),
            new OptionsWriting(
                new OptionsStore(store, NullLogger.Instance),
                gate ?? new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance)),
            FollowingUp(followUp ?? new FollowUpScanCoalescer(TimeProvider.System, NullLogger<FollowUpScanCoalescer>.Instance)),
            providers ?? TestProviderCatalogues.EverySource(),
            log ?? NullLogger.Instance);

    // Lists no performer.
    public static ImportFollowUp FollowingUp(FollowUpScanCoalescer scan)
        => new(scan, new ArrivedScenes((_, _) => Task.CompletedTask));
}
