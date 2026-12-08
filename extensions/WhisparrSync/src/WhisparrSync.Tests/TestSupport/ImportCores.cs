using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Import;
using WhisparrSync.Linking;
using WhisparrSync.Options;

namespace WhisparrSync.Tests.TestSupport;

// The import core over a case's own doubles. A part the case does not name gets a fresh instance
// that nothing else reads.
internal static class ImportCores
{
    public static ImportCore Over(
        string root,
        ICoveLibraryPort library,
        IImportPathPort paths,
        FakeStore store,
        ITreeLinkPort? links = null,
        OptionsWriteGate? gate = null,
        FollowUpScanCoalescer? followUp = null,
        ILogger? log = null)
        => new(
            InstanceRoots.Of(root),
            library,
            new ImportFilesystem(paths, links ?? new RecordingTreeLinkPort()),
            new OptionsWriting(
                new OptionsStore(store, NullLogger.Instance),
                gate ?? new OptionsWriteGate(NullLogger<OptionsWriteGate>.Instance)),
            followUp ?? new FollowUpScanCoalescer(TimeProvider.System, NullLogger<FollowUpScanCoalescer>.Instance),
            log ?? NullLogger.Instance);
}
