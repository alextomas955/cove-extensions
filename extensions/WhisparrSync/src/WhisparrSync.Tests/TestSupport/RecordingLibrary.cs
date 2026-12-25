using WhisparrSync.Identity;
using WhisparrSync.Import;

namespace WhisparrSync.Tests.TestSupport;

// Arguments and not counts: a fake recording only how often it was called would pass a test of "the
// file the extension verified reaches the host" whatever path was handed over. The one count kept
// is the enrichment call's, because "at most once per scene" is a claim about the count. A false
// reached is this extension's container not producing the host's import service at all, which
// differs from a file the host declined.
internal sealed class RecordingLibrary(bool reached, IReadOnlyList<string> roots) : ICoveLibraryPort
{
    public List<(string Path, int? VideoId)> Imported { get; } = [];

    public List<(int VideoId, string Endpoint, string RemoteId)> Stamped { get; } = [];

    public List<(int VideoId, string Endpoint, string RemoteId)> Enriched { get; } = [];

    public List<(int VideoId, string Endpoint, string RemoteId)> ExistingIdentities { get; } = [];

    public Dictionary<string, HeldFile> Held { get; } = [];

    // The count is the claim here: the answer is derived per delivery, so a delivery that skipped the
    // read would be working from something remembered.
    public List<string> Probed { get; } = [];

    public List<string> ConfiguredEndpoints { get; } = [];

    public List<IReadOnlyList<string>> Scans { get; } = [];

    public bool FollowUpScanIsReachable { get; set; } = true;

    public Exception? EnrichmentFailure { get; set; }

    public Action? Enriching { get; set; }

    public bool IdentityIsAmbiguous { get; set; }

    public IReadOnlyList<string> ReadLibraryRoots() => roots;

    public IReadOnlyList<string> ReadConfiguredMetadataEndpoints() => ConfiguredEndpoints;

    // Answered here the way the port answers it, never raised: the containment lives in the port, and
    // a fake that raised would be standing in for the host rather than for the seam.
    public Exception? ImportFailure { get; set; }

    public Task<LibraryImport> ImportVideoAsync(string path, int? videoId, CancellationToken ct)
    {
        Imported.Add((path, videoId));
        if (!reached)
        {
            return Task.FromResult(new LibraryImport(LibraryImportOutcome.ServiceUnavailable, null));
        }

        if (ImportFailure is not null)
        {
            return Task.FromResult(new LibraryImport(LibraryImportOutcome.HostRefused, null));
        }

        return Task.FromResult(
            new LibraryImport(LibraryImportOutcome.Registered, videoId ?? 1)
            {
                FileId = Adds(path),
                HeldBefore = HeldBefore,
            });
    }

    // The rows an import answers its item held before it.
    public IReadOnlyList<int> HeldBefore { get; set; } = [];

    public List<(int VideoId, IReadOnlyList<int> Files)> Detached { get; } = [];

    public Task<int> DetachSupersededFilesAsync(
        int videoId, IReadOnlyList<int> superseded, CancellationToken ct)
    {
        Detached.Add((videoId, superseded));
        return Task.FromResult(superseded.Count);
    }

    // Where each file row this library answered is now. A case moves a file by writing here.
    public Dictionary<int, string> FilePaths { get; } = [];

    public int Adds(string path)
    {
        var fileId = 1000 + FilePaths.Count;
        FilePaths[fileId] = path;
        return fileId;
    }

    public void Holds(string path, int? videoId) => Held[path] = new HeldFile(Adds(path), videoId);

    public Task<bool> StartFollowUpScanAsync(IReadOnlyList<int> fileIds, CancellationToken ct)
    {
        if (!FollowUpScanIsReachable)
        {
            return Task.FromResult(false);
        }

        Scans.Add([.. fileIds.Select(fileId => FilePaths[fileId])]);
        return Task.FromResult(true);
    }

    public Task<HeldFile?> HeldFileAtAsync(string path, CancellationToken ct)
    {
        Probed.Add(path);
        return Task.FromResult(Held.GetValueOrDefault(path));
    }

    // When the library added a file, by its path. A file no case dates is an old one.
    public Dictionary<string, DateTimeOffset> AddedAt { get; } = [];

    // The size the library recorded for a file, by its path.
    public Dictionary<string, long> Sizes { get; } = [];

    public Task<IReadOnlyList<HeldName>> HeldNamesOfAsync(int videoId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<HeldName>>(
            [.. Held.Where(row => row.Value.VideoId == videoId)
                .Select(row => new HeldName(
                    row.Value.FileId,
                    row.Key,
                    AddedAt.GetValueOrDefault(row.Key),
                    Sizes.GetValueOrDefault(row.Key)))
                .OrderBy(name => name.Path, StringComparer.Ordinal)]);

    public HashSet<int> WithNoDetails { get; } = [];

    public Task<bool> HasNoDetailsAsync(int videoId, CancellationToken ct)
        => Task.FromResult(WithNoDetails.Contains(videoId));

    public Task<IdentityResolution> ResolveByRemoteIdAsync(
        string endpoint, string remoteId, CancellationToken ct)
    {
        if (IdentityIsAmbiguous)
        {
            return Task.FromResult(IdentityResolution.TooMany);
        }

        var carriers = Rows()
            .Where(row => row.RemoteId == remoteId
                && EndpointMatchGuard.SameSource(row.Endpoint, endpoint))
            .Select(row => row.VideoId)
            .Distinct()
            .ToList();

        return Task.FromResult(carriers.Count switch
        {
            0 => IdentityResolution.Unmatched,
            1 => IdentityResolution.At(carriers[0]),
            _ => IdentityResolution.TooMany,
        });
    }

    public Task<bool> StampIdentityAsync(
        int videoId, string endpoint, string remoteId, CancellationToken ct)
    {
        if (Rows().Any(row => row.VideoId == videoId
            && EndpointMatchGuard.SameSource(row.Endpoint, endpoint)))
        {
            return Task.FromResult(false);
        }

        Stamped.Add((videoId, endpoint, remoteId));
        return Task.FromResult(true);
    }

    public Task<bool> EnrichAsync(int videoId, string endpoint, string remoteId, CancellationToken ct)
    {
        Enriched.Add((videoId, endpoint, remoteId));
        Enriching?.Invoke();
        return EnrichmentFailure is { } failure ? Task.FromException<bool>(failure) : Task.FromResult(true);
    }

    private IEnumerable<(int VideoId, string Endpoint, string RemoteId)> Rows()
        => ExistingIdentities.Concat(Stamped);
}
